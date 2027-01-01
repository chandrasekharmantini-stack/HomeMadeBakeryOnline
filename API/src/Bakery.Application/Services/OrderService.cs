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
    Task<OrderDto> UpdateStatusAsync(int orderId, OrderStatus newStatus, string? remarks, string changedBy, CancellationToken ct);
    Task<OrderDto> UpdateAsync(int orderId, UpdateOrderRequest request, string changedBy, CancellationToken ct);
    Task<IReadOnlyList<OrderStatusHistoryDto>> GetHistoryAsync(int orderId, CancellationToken ct);
}

public sealed class OrderService : IOrderService
{
    private const string OrderNumberAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly IOrderRepository _orders;
    private readonly ICartRepository _carts;
    private readonly IAddressRepository _addresses;
    private readonly IProductRepository _products;
    private readonly IIdentityService _identity;
    private readonly IEmailNotificationService _notifications;
    private readonly OrderStatusProcessor _statusProcessor;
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
        IEmailNotificationService notifications,
        OrderStatusProcessor statusProcessor,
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
        _statusProcessor = statusProcessor;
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

            // Save first so the order has its id, then queue the emails; both commit atomically with the transaction.
            await _uow.SaveChangesAsync(token);
            await _notifications.QueueOrderPlacedAsync(newOrder, products.Values.ToList(), token);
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

    public async Task<OrderDto> UpdateStatusAsync(int orderId, OrderStatus newStatus, string? remarks, string changedBy, CancellationToken ct)
    {
        var order = await _uow.ExecuteInTransactionAsync(async token =>
        {
            var existing = await _orders.GetByIdAsync(orderId, track: true, token) ?? throw new NotFoundException("Order not found.");

            // History, stock return and the customer email are saved together with the status change, or not at all.
            await _statusProcessor.ApplyAsync(existing, newStatus, changedBy, remarks, notifyCustomer: true, token);
            await _uow.SaveChangesAsync(token);
            return existing;
        }, ct);

        _logger.LogInformation("Order {OrderNumber} moved to {Status}", order.OrderNumber, order.OrderStatus);
        return OrderMapping.ToDto(order);
    }

    public async Task<OrderDto> UpdateAsync(int orderId, UpdateOrderRequest request, string changedBy, CancellationToken ct)
    {
        var (order, changed) = await _uow.ExecuteInTransactionAsync(async token =>
        {
            var existing = await _orders.GetByIdAsync(orderId, track: true, token) ?? throw new NotFoundException("Order not found.");
            if (!existing.IsModifiable)
            {
                throw new BusinessRuleException($"A {existing.OrderStatus} order cannot be modified.");
            }

            var before = OrderSnapshot.From(existing);
            var stockDelta = new Dictionary<int, int>();

            if (request.Items is not null)
            {
                await ApplyItemChangesAsync(existing, request.Items, stockDelta, token);
            }

            if (request.DeliveryAddress is not null)
            {
                var a = request.DeliveryAddress;
                existing.ChangeDeliveryAddress(new AddressSnapshot(
                    a.AddressLine1.Trim(), NullIfBlank(a.AddressLine2), a.City.Trim(), a.State.Trim(), a.Pincode.Trim(),
                    NullIfBlank(a.Landmark), a.AddressType.ToString()));
            }

            if (request.DeliveryCharge.HasValue)
            {
                existing.ChangeDeliveryCharge(request.DeliveryCharge.Value);
            }

            // Re-submitting an identical edit changes nothing, so nothing is saved and no email is sent.
            if (OrderSnapshot.From(existing).IsEquivalentTo(before))
            {
                return (existing, false);
            }

            foreach (var (productId, delta) in stockDelta.Where(d => d.Value != 0).OrderBy(d => d.Key))
            {
                if (delta < 0)
                {
                    await _products.IncrementStockAsync(productId, -delta, Now, token);
                }
                else if (!await _products.TryDecrementStockAsync(productId, delta, Now, token))
                {
                    var name = existing.Items.First(i => i.ProductId == productId).ProductNameSnapshot;
                    throw new ConflictException($"Insufficient stock for '{name}'.");
                }
            }

            existing.RecordModification(changedBy, string.IsNullOrWhiteSpace(request.Reason) ? "Order modified" : request.Reason, Now);
            await _notifications.QueueOrderModifiedAsync(existing, before, request.Reason?.Trim(), Now, token);
            await _uow.SaveChangesAsync(token);
            return (existing, true);
        }, ct);

        if (changed)
        {
            _logger.LogInformation("Order {OrderNumber} modified by admin, new total {Total}", order.OrderNumber, order.TotalAmount);
        }

        return OrderMapping.ToDto(order);
    }

    public async Task<IReadOnlyList<OrderStatusHistoryDto>> GetHistoryAsync(int orderId, CancellationToken ct)
    {
        if (await _orders.GetByIdAsync(orderId, track: false, ct) is null) throw new NotFoundException("Order not found.");

        return (await _orders.GetHistoryAsync(orderId, ct))
            .Select(h => new OrderStatusHistoryDto(h.PreviousStatus, h.NewStatus, h.ChangedBy, h.Remarks, h.ChangedAt))
            .ToList();
    }

    /// <summary>Updates kept lines, adds new product lines, then drops lines that were left out (in that order, so an order never becomes empty mid-way).</summary>
    private async Task ApplyItemChangesAsync(
        Order order, List<UpdateOrderItemRequest> items, Dictionary<int, int> stockDelta, CancellationToken ct)
    {
        var existingIds = order.Items.Select(i => i.Id).ToHashSet();
        var unknown = items.Where(i => i.ItemId.HasValue && !existingIds.Contains(i.ItemId.Value)).Select(i => i.ItemId!.Value).ToList();
        if (unknown.Count > 0)
        {
            throw new RequestValidationException("items", $"Order item(s) {string.Join(", ", unknown)} do not belong to this order.");
        }

        var newLines = items.Where(i => i.ProductId.HasValue).ToList();
        var products = newLines.Count == 0
            ? new Dictionary<int, Product>()
            : (await _products.GetByIdsAsync(newLines.Select(l => l.ProductId!.Value).Distinct().ToList(), ct)).ToDictionary(p => p.Id);

        void AddDelta(int productId, int delta) =>
            stockDelta[productId] = stockDelta.GetValueOrDefault(productId) + delta;

        foreach (var line in order.Items.ToList())
        {
            var requested = items.FirstOrDefault(i => i.ItemId == line.Id);
            if (requested is null) continue;

            if (requested.Quantity != line.Quantity)
            {
                AddDelta(line.ProductId, requested.Quantity - line.Quantity);
                order.ChangeItemQuantity(line, requested.Quantity);
            }

            // null keeps the current instructions; blank clears them.
            if (requested.SpecialInstructions is not null)
            {
                line.SpecialInstructions = NullIfBlank(requested.SpecialInstructions);
            }
        }

        foreach (var line in newLines)
        {
            if (!products.TryGetValue(line.ProductId!.Value, out var product) || !product.IsAvailable)
            {
                throw new BusinessRuleException($"Product {line.ProductId} is not available.");
            }

            var evaluation = CustomisationRules.Evaluate(product, line.OptionIds ?? new List<int>(), line.SpecialInstructions);
            if (!evaluation.IsValid)
            {
                throw new BusinessRuleException(string.Join(" ", evaluation.Errors));
            }

            order.AddItem(
                product.Id,
                product.Name,
                product.Price,
                line.Quantity,
                string.Join(", ", product.Ingredients.OrderBy(i => i.SortOrder).Select(i => i.Name)),
                OrderMapping.SerializeCustomisations(evaluation.Selections),
                NullIfBlank(line.SpecialInstructions));
            AddDelta(product.Id, line.Quantity);
        }

        var keptIds = items.Where(i => i.ItemId.HasValue).Select(i => i.ItemId!.Value).ToHashSet();
        foreach (var line in order.Items.Where(i => i.Id != 0 && !keptIds.Contains(i.Id)).ToList())
        {
            AddDelta(line.ProductId, -line.Quantity);
            order.RemoveItem(line);
            _orders.RemoveItem(line);
        }
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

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
