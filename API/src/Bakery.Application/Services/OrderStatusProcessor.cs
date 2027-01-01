using Bakery.Application.Abstractions;
using Bakery.Domain.Entities;
using Bakery.Domain.Enums;

namespace Bakery.Application.Services;

/// <summary>
/// Applies one status transition to an order: validates it, returns stock on cancellation, and queues the customer email.
/// It never saves; the caller commits everything in one transaction.
/// </summary>
public sealed class OrderStatusProcessor
{
    private readonly IProductRepository _products;
    private readonly IEmailNotificationService _notifications;
    private readonly TimeProvider _clock;

    public OrderStatusProcessor(IProductRepository products, IEmailNotificationService notifications, TimeProvider clock)
    {
        _products = products;
        _notifications = notifications;
        _clock = clock;
    }

    public async Task ApplyAsync(
        Order order, OrderStatus newStatus, string changedBy, string? remarks, bool notifyCustomer, CancellationToken ct)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var previous = order.OrderStatus;
        var previousPaymentStatus = order.PaymentStatus;
        var restock = order.ChangeStatus(newStatus, now, changedBy, remarks);

        if (restock)
        {
            // Cancelling returns reserved stock. The order's concurrency token makes sure this only commits once.
            foreach (var item in order.Items.OrderBy(i => i.ProductId))
            {
                await _products.IncrementStockAsync(item.ProductId, item.Quantity, now, ct);
            }
        }

        if (notifyCustomer)
        {
            await _notifications.QueueOrderStatusChangedAsync(
                order,
                new OrderStatusChange(previous, newStatus, now, remarks, previousPaymentStatus, order.PaymentStatus),
                ct);
        }
    }
}
