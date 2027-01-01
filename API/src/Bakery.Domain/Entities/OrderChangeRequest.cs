using Bakery.Domain.Common;
using Bakery.Domain.Enums;

namespace Bakery.Domain.Entities;

/// <summary>A customer's request to cancel or modify an order. Submitting it never changes the order by itself.</summary>
public class OrderChangeRequest
{
    private OrderChangeRequest()
    {
    }

    public int Id { get; private set; }
    public int OrderId { get; private set; }
    public Guid CustomerId { get; private set; }
    public OrderRequestType Type { get; private set; }
    public OrderRequestStatus Status { get; private set; }
    public string Reason { get; private set; } = string.Empty;

    /// <summary>What the customer wants changed (modification requests).</summary>
    public string? RequestedChanges { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime? DecidedAt { get; private set; }
    public string? DecidedBy { get; private set; }
    public string? AdminRemarks { get; private set; }

    public static OrderChangeRequest Create(
        int orderId, Guid customerId, OrderRequestType type, string reason, string? requestedChanges, DateTime utcNow) =>
        new()
        {
            OrderId = orderId,
            CustomerId = customerId,
            Type = type,
            Status = OrderRequestStatus.Pending,
            Reason = reason.Trim(),
            RequestedChanges = string.IsNullOrWhiteSpace(requestedChanges) ? null : requestedChanges.Trim(),
            CreatedAt = utcNow
        };

    public void Decide(bool approve, string decidedBy, string? remarks, DateTime utcNow)
    {
        if (Status != OrderRequestStatus.Pending)
        {
            throw new DomainException("This request has already been decided.");
        }

        Status = approve ? OrderRequestStatus.Approved : OrderRequestStatus.Rejected;
        DecidedBy = decidedBy;
        AdminRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
        DecidedAt = utcNow;
    }
}
