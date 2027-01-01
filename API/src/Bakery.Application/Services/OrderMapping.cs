using System.Text.Json;
using Bakery.Application.Dtos;
using Bakery.Domain.Entities;

namespace Bakery.Application.Services;

public static class OrderMapping
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<CustomisationSelection> ParseCustomisations(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<CustomisationSelection>();
        try
        {
            return JsonSerializer.Deserialize<List<CustomisationSelection>>(json, JsonOptions) ?? new List<CustomisationSelection>();
        }
        catch (JsonException)
        {
            return Array.Empty<CustomisationSelection>();
        }
    }

    public static string SerializeCustomisations(IEnumerable<CustomisationSelection> selections) =>
        JsonSerializer.Serialize(selections, JsonOptions);

    public static OrderDto ToDto(Order order) =>
        new(order.Id,
            order.OrderNumber,
            order.OrderDate,
            order.OrderStatus,
            order.PaymentMethod,
            order.PaymentStatus,
            new OrderCustomerDto(order.CustomerId, order.CustomerNameSnapshot, order.CustomerEmailSnapshot, order.CustomerMobileSnapshot),
            AddressSnapshot.Deserialize(order.DeliveryAddressSnapshot),
            order.SubTotal,
            order.DeliveryCharge,
            order.TotalAmount,
            order.Items.Select(i => new OrderItemDto(
                i.Id,
                i.ProductId,
                i.ProductNameSnapshot,
                i.UnitPriceSnapshot,
                i.Quantity,
                i.LineTotal,
                i.IngredientsSnapshot,
                ParseCustomisations(i.CustomisationDetails),
                i.SpecialInstructions)).ToList(),
            order.NextAllowedStatuses);

    public static OrderSummaryDto ToSummary(Order order) =>
        new(order.Id,
            order.OrderNumber,
            order.OrderDate,
            order.OrderStatus,
            order.PaymentStatus,
            order.CustomerNameSnapshot,
            order.Items.Sum(i => i.Quantity),
            order.TotalAmount);
}
