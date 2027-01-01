using Bakery.Domain.Entities;
using Bakery.Domain.Enums;

namespace Bakery.Application.Services;

public sealed record OrderLineSnapshot(string ProductName, int Quantity, decimal UnitPrice, decimal LineTotal, string Details);

/// <summary>Point-in-time copy of the customer-visible parts of an order, used to show "previous vs updated" in emails.</summary>
public sealed record OrderSnapshot(
    IReadOnlyList<OrderLineSnapshot> Lines,
    string DeliveryAddress,
    decimal SubTotal,
    decimal DeliveryCharge,
    decimal TotalAmount,
    OrderStatus Status)
{
    public static OrderSnapshot From(Order order) =>
        new(order.Items.Select(i => new OrderLineSnapshot(
                i.ProductNameSnapshot, i.Quantity, i.UnitPriceSnapshot, i.LineTotal, DescribeDetails(i))).ToList(),
            AddressSnapshot.Deserialize(order.DeliveryAddressSnapshot)?.ToDisplayString() ?? string.Empty,
            order.SubTotal,
            order.DeliveryCharge,
            order.TotalAmount,
            order.OrderStatus);

    private static string DescribeDetails(OrderItem item)
    {
        var parts = OrderMapping.ParseCustomisations(item.CustomisationDetails).Select(s => $"{s.Group}: {s.Option}").ToList();
        if (!string.IsNullOrWhiteSpace(item.SpecialInstructions)) parts.Add($"Instructions: {item.SpecialInstructions}");
        return string.Join("; ", parts);
    }

    /// <summary>True when nothing the customer can see differs, so no notification is needed.</summary>
    public bool IsEquivalentTo(OrderSnapshot other) =>
        DeliveryAddress == other.DeliveryAddress
        && SubTotal == other.SubTotal
        && DeliveryCharge == other.DeliveryCharge
        && TotalAmount == other.TotalAmount
        && Lines.SequenceEqual(other.Lines);
}
