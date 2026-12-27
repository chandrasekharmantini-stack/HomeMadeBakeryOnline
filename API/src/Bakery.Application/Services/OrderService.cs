using System.Security.Cryptography;
using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Application.Options;
using Bakery.Domain.Entities;
using Bakery.Domain.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bakery.Application.Services;

public interface IOrderService
{
    Task<OrderDto> PlaceOrderAsync(Guid customerId, PlaceOrderRequest request, CancellationToken ct);
    Task<PagedResult<OrderSummaryDto>> ListForCustomerAsync(Guid customerId, int page, int pageSize, CancellationToken ct);
    Task<OrderDto> GetForCustomerAsync(Guid customerId, int orderId, CancellationToken ct);
    Task<PagedResult<OrderSummaryDto>> ListAllAsync(OrderStatus? status, DateTime? fromUtc, DateTime? toUtc, string? search, int page, int pageSize, CancellationToken ct);
    Task<OrderDto> GetAsync(int orderId, CancellationToken ct);
    Task<OrderDto> UpdateStatusAsync(int orderId, OrderStatus newStatus, CancellationToken ct);
}

public sealed class OrderService : IOrderService
{
    private const string OrderNumberAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly IOrderRepository _orders;
    private readonly ICartRepository _carts;
    private readonly IAddressRepository _addresses;
    private readonly IProductRepository _products;
    private readonly IIdentityService _identity;
    private readonly INotificationService _notifications;
    private readonly IUnitOfWork _uow;
    private readonly DeliveryOptions _delivery;
    private readonly TimeProvider _clock;
    private readonly ILogger<OrderService> _logger;

    public OrderService(
        IOrderRepository orders,
        ICartRepository carts,
        IAddressRepository addresses,
        IProductRepository products,
        IIdentityService identity,
        INotificationService notifications,
        IUnitOfWork uow,
        IOptions<DeliveryOptions> delivery,
        TimeProvider clock,
        ILogger<OrderService> logger)
    {
        _orders = orders;
        _carts = carts;
        _addresses = addresses;
        _products = products;
        _identity = identity;
        _notifications = notifications;
        _uow = uow;
        _delivery = delivery.Value;
        _clock = clock;
        _logger = logger;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public async Task<OrderDto> PlaceOrderAsync(Guid customerId, PlaceOrderRequest request, CancellationToken ct)
    {
        var customer = await _identity.GetByIdAsync(customerId, ct) ?? throw new NotFoundException("Customer not found.");

        // One transaction covers stock reservation, the order, the cart clearing and the queued emails.
        // If anything fails, nothing is committed and no stock is lost.
        var order = await _uow.ExecuteInTransactionAsync(async token =>
        {
            var address = await _addresses.GetOwnedAsync(request.AddressId, customerId, token)
                          ?? throw new NotFoundException("Delivery address not found.");

            var cart = await _carts.GetOrCreateAsync(customerId, token);
            if (cart.Items.Count == 0)
            {
                throw new BusinessRuleException("Your cart is empty.");
            }

            var products = (await _products.GetByIdsAsync(cart.Items.Select(i => i.ProductId).Distinct().ToList(), token))
                .ToDictionary(p => p.Id);

            // Re-validate every line against current catalogue data; nothing from the cart or client is trusted.
            var lines = new List<(CartItem Item, Product Product, IReadOnlyList<CustomisationSelection> Selections)>();
            var problems = new List<string>();
            foreach (var item in cart.Items.OrderBy(i => i.Id))
            {
                if (!products.TryGetValue(item.ProductId, out var product) || !product.IsAvailable)
                {
                    problems.Add("An item in your cart is no longer available.");
                    continue;
                }

                var evaluation = CustomisationRules.Evaluate(product, item.OptionIds, item.SpecialInstructions);
                problems.AddRange(evaluation.Errors);
                lines.Add((item, product, evaluation.Selections));
            }

            if (problems.Count > 0)
            {
                throw new BusinessRuleException(string.Join(" ", problems.Distinct()));
            }

            var subTotal = lines.Sum(l => decimal.Round(l.Product.Price * l.Item.Quantity, 2, MidpointRounding.AwayFromZero));
            var newOrder = Order.Create(
                await GenerateOrderNumberAsync(token),
                customerId,
                customer.FullName,
                customer.Email,
                customer.MobileNumber,
                address.ToSnapshot(),
                DeliveryPricing.Calculate(subTotal, _delivery),
                request.PaymentMethod,
                Now);

            foreach (var line in lines)
            {
                newOrder.AddItem(
                    line.Product.Id,
                    line.Product.Name,
                    line.Product.Price,
                    line.Item.Quantity,
                    string.Join(", ", line.Product.Ingredients.OrderBy(i => i.SortOrder).Select(i => i.Name)),
                    OrderMapping.SerializeCustomisations(line.Selections),
                    line.Item.SpecialInstructions);
            }

            // Reserve stock. Each decrement is one atomic conditional UPDATE, so concurrent buyers can never
            // push stock below zero. Ordering by product id keeps lock order consistent and avoids deadlocks.
            foreach (var group in lines.GroupBy(l => l.Product.Id).OrderBy(g => g.Key))
            {
                var quantity = group.Sum(l => l.Item.Quantity);
                if (!await _products.TryDecrementStockAsync(group.Key, quantity, Now, token))
                {
                    throw new ConflictException($"Insufficient stock for '{group.First().Product.Name}'. Please adjust your cart.");
                }
            }

            _orders.Add(newOrder);
            _carts.RemoveItems(cart.Items.ToList());
            cart.Items.Clear();
            cart.UpdatedAt = Now;

            await _notifications.QueueOrderPlacedAsync(newOrder, token);
            await _uow.SaveChangesAsync(token);
            return newOrder;
        }, ct);

        _logger.LogInformation("Order {OrderNumber} placed by {CustomerId} total {Total}", order.OrderNumber, customerId, order.TotalAmount);
        return OrderMapping.ToDto(order);
    }

    public async Task<PagedResult<OrderSummaryDto>> ListForCustomerAsync(Guid customerId, int page, int pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var result = await _orders.ListForCustomerAsync(customerId, p, size, ct);
        return new PagedResult<OrderSummaryDto>(result.Items.Select(OrderMapping.ToSummary).ToList(), result.Page, result.PageSize, result.TotalCount);
    }

    public async Task<OrderDto> GetForCustomerAsync(Guid customerId, int orderId, CancellationToken ct) =>
        OrderMapping.ToDto(await _orders.GetOwnedAsync(orderId, customerId, ct) ?? throw new NotFoundException("Order not found."));

    public async Task<PagedResult<OrderSummaryDto>> ListAllAsync(
        OrderStatus? status, DateTime? fromUtc, DateTime? toUtc, string? search, int page, int pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var result = await _orders.ListAsync(
            new OrderQuery(status, fromUtc, toUtc, string.IsNullOrWhiteSpace(search) ? null : search.Trim(), p, size), ct);
        return new PagedResult<OrderSummaryDto>(result.Items.Select(OrderMapping.ToSummary).ToList(), result.Page, result.PageSize, result.TotalCount);
    }

    public async Task<OrderDto> GetAsync(int orderId, CancellationToken ct) =>
        OrderMapping.ToDto(await _orders.GetByIdAsync(orderId, track: false, ct) ?? throw new NotFoundException("Order not found."));

    public async Task<OrderDto> UpdateStatusAsync(int orderId, OrderStatus newStatus, CancellationToken ct)
    {
        var order = await _uow.ExecuteInTransactionAsync(async token =>
        {
            var existing = await _orders.GetByIdAsync(orderId, track: true, token) ?? throw new NotFoundException("Order not found.");
            var restock = existing.ChangeStatus(newStatus, Now);

            if (restock)
            {
                // Cancelling returns reserved stock. The order's concurrency token makes sure this only commits once.
                foreach (var item in existing.Items.OrderBy(i => i.ProductId))
                {
                    await _products.IncrementStockAsync(item.ProductId, item.Quantity, Now, token);
                }
            }

            await _uow.SaveChangesAsync(token);
            return existing;
        }, ct);

        _logger.LogInformation("Order {OrderNumber} moved to {Status}", order.OrderNumber, order.OrderStatus);
        return OrderMapping.ToDto(order);
    }

    private async Task<string> GenerateOrderNumberAsync(CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var suffix = string.Create(6, 0, (span, _) =>
            {
                for (var i = 0; i < span.Length; i++) span[i] = OrderNumberAlphabet[RandomNumberGenerator.GetInt32(OrderNumberAlphabet.Length)];
            });
            var number = $"HMB-{Now:yyyyMMdd}-{suffix}";
            if (!await _orders.OrderNumberExistsAsync(number, ct)) return number;
        }

        throw new InvalidOperationException("Could not generate a unique order number.");
    }
}
