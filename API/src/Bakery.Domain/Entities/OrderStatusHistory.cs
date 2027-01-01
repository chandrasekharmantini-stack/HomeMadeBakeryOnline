using Bakery.Domain.Enums;

namespace Bakery.Domain.Entities;

/// <summary>Audit trail of an order: its creation, every status change and every admin modification.</summary>
public class OrderStatusHistory
{
    private OrderStatusHistory()
    {
    }

    public int Id { get; private set; }
    public int OrderId { get; private set; }

    /// <summary>Null for the entry that records the order being placed.</summary>
    public OrderStatus? PreviousStatus { get; private set; }
    public OrderStatus NewStatus { get; private set; }
    public string ChangedBy { get; private set; } = string.Empty;
    public string? Remarks { get; private set; }
    public DateTime ChangedAt { get; private set; }

    public static OrderStatusHistory Record(
        OrderStatus? previous, OrderStatus current, string changedBy, string? remarks, DateTime utcNow) =>
        new()
        {
            PreviousStatus = previous,
            NewStatus = current,
            ChangedBy = changedBy,
            Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim(),
            ChangedAt = utcNow
        };
}
