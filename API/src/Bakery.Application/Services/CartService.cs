using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Application.Options;
using Bakery.Domain.Entities;
using Microsoft.Extensions.Options;

namespace Bakery.Application.Services;

public interface ICartService
{
    Task<CartDto> GetCartAsync(Guid customerId, CancellationToken ct);
    Task<CartDto> AddItemAsync(Guid customerId, AddCartItemRequest request, CancellationToken ct);
    Task<CartDto> UpdateQuantityAsync(Guid customerId, int itemId, UpdateCartItemRequest request, CancellationToken ct);
    Task<CartDto> RemoveItemAsync(Guid customerId, int itemId, CancellationToken ct);
    Task<CartDto> ClearAsync(Guid customerId, CancellationToken ct);
}

public sealed class CartService : ICartService
{
    private readonly ICartRepository _carts;
    private readonly IProductRepository _products;
    private readonly IUnitOfWork _uow;
    private readonly IImageStorage _storage;
    private readonly DeliveryOptions _delivery;
    private readonly TimeProvider _clock;

    public CartService(
        ICartRepository carts,
        IProductRepository products,
        IUnitOfWork uow,
        IImageStorage storage,
        IOptions<DeliveryOptions> delivery,
        TimeProvider clock)
    {
        _carts = carts;
        _products = products;
        _uow = uow;
        _storage = storage;
        _delivery = delivery.Value;
        _clock = clock;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public async Task<CartDto> GetCartAsync(Guid customerId, CancellationToken ct)
    {
        var cart = await _carts.GetOrCreateAsync(customerId, ct);
        return await BuildDtoAsync(cart, ct);
    }

    public async Task<CartDto> AddItemAsync(Guid customerId, AddCartItemRequest request, CancellationToken ct)
    {
        // Only the product id, quantity and option ids are taken from the client; price always comes from the database.
        var product = await _products.GetDetailsAsync(request.ProductId, track: false, ct)
                      ?? throw new NotFoundException("Product not found.");
        if (!product.IsAvailable)
        {
            throw new BusinessRuleException($"'{product.Name}' is currently unavailable.");
        }

        var evaluation = CustomisationRules.Evaluate(product, request.OptionIds ?? new List<int>(), request.SpecialInstructions);
        if (!evaluation.IsValid)
        {
            throw new RequestValidationException("customisation", string.Join(" ", evaluation.Errors));
        }

        var cart = await _carts.GetOrCreateAsync(customerId, ct);

        // Total requested across every line of this product must fit in stock.
        var alreadyInCart = cart.Items.Where(i => i.ProductId == product.Id).Sum(i => i.Quantity);
        EnsureStock(product, alreadyInCart + request.Quantity);

        var line = cart.AddOrMerge(product.Id, request.Quantity, request.OptionIds ?? new List<int>(), request.SpecialInstructions, Now);
        if (line.Quantity > Validators.OrderingLimits.MaxQuantityPerLine)
        {
            throw new BusinessRuleException($"You can order at most {Validators.OrderingLimits.MaxQuantityPerLine} of one item per line.");
        }

        await _uow.SaveChangesAsync(ct);
        return await BuildDtoAsync(cart, ct);
    }

    public async Task<CartDto> UpdateQuantityAsync(Guid customerId, int itemId, UpdateCartItemRequest request, CancellationToken ct)
    {
        var cart = await _carts.GetOrCreateAsync(customerId, ct);
        var item = cart.Items.FirstOrDefault(i => i.Id == itemId) ?? throw new NotFoundException("Cart item not found.");

        var product = await _products.GetDetailsAsync(item.ProductId, track: false, ct);
        if (product is null || !product.IsAvailable)
        {
            throw new BusinessRuleException("This product is no longer available. Remove it from your cart.");
        }

        var otherLines = cart.Items.Where(i => i.ProductId == item.ProductId && i.Id != item.Id).Sum(i => i.Quantity);
        EnsureStock(product, otherLines + request.Quantity);

        item.Quantity = request.Quantity;
        cart.UpdatedAt = Now;
        await _uow.SaveChangesAsync(ct);
        return await BuildDtoAsync(cart, ct);
    }

    public async Task<CartDto> RemoveItemAsync(Guid customerId, int itemId, CancellationToken ct)
    {
        var cart = await _carts.GetOrCreateAsync(customerId, ct);
        var item = cart.Items.FirstOrDefault(i => i.Id == itemId) ?? throw new NotFoundException("Cart item not found.");

        cart.Items.Remove(item);
        _carts.RemoveItem(item);
        cart.UpdatedAt = Now;
        await _uow.SaveChangesAsync(ct);
        return await BuildDtoAsync(cart, ct);
    }

    public async Task<CartDto> ClearAsync(Guid customerId, CancellationToken ct)
    {
        var cart = await _carts.GetOrCreateAsync(customerId, ct);
        var items = cart.Items.ToList();
        cart.Items.Clear();
        _carts.RemoveItems(items);
        cart.UpdatedAt = Now;
        await _uow.SaveChangesAsync(ct);
        return await BuildDtoAsync(cart, ct);
    }

    private static void EnsureStock(Product product, int requested)
    {
        if (requested > product.AvailableQuantity)
        {
            throw new ConflictException(product.AvailableQuantity == 0
                ? $"'{product.Name}' is out of stock."
                : $"Only {product.AvailableQuantity} of '{product.Name}' available.");
        }
    }

    private async Task<CartDto> BuildDtoAsync(Cart cart, CancellationToken ct)
    {
        var ids = cart.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = ids.Count == 0
            ? new Dictionary<int, Product>()
            : (await _products.GetByIdsAsync(ids, ct)).ToDictionary(p => p.Id);

        var stockByProduct = cart.Items.GroupBy(i => i.ProductId).ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        var lines = new List<CartItemDto>();

        foreach (var item in cart.Items.OrderBy(i => i.Id))
        {
            var issues = new List<string>();
            if (!products.TryGetValue(item.ProductId, out var product))
            {
                lines.Add(new CartItemDto(item.Id, item.ProductId, "Unavailable product", null, string.Empty, 0m, item.Quantity, 0m, 0,
                    item.OptionIds, Array.Empty<CustomisationSelection>(), item.SpecialInstructions, false,
                    new[] { "This product no longer exists." }));
                continue;
            }

            if (!product.IsAvailable) issues.Add($"'{product.Name}' is currently unavailable.");
            else if (stockByProduct[item.ProductId] > product.AvailableQuantity)
                issues.Add($"Only {product.AvailableQuantity} of '{product.Name}' available.");

            var evaluation = CustomisationRules.Evaluate(product, item.OptionIds, item.SpecialInstructions);
            issues.AddRange(evaluation.Errors);

            var image = product.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).FirstOrDefault();
            lines.Add(new CartItemDto(
                item.Id, product.Id, product.Name, image is null ? null : _storage.GetPublicUrl(image.StoragePath), product.Unit,
                product.Price, item.Quantity, decimal.Round(product.Price * item.Quantity, 2, MidpointRounding.AwayFromZero),
                product.AvailableQuantity, item.OptionIds, evaluation.Selections, item.SpecialInstructions,
                issues.Count == 0, issues));
        }

        var subTotal = lines.Sum(l => l.LineTotal);
        var charge = DeliveryPricing.Calculate(subTotal, _delivery);
        return new CartDto(lines, lines.Sum(l => l.Quantity), subTotal, charge, subTotal + charge, lines.Any(l => !l.IsValid));
    }
}
