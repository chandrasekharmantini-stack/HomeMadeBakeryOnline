using System.Net;
using System.Text;
using Bakery.Application.Dtos;
using Bakery.Domain.Entities;

namespace Bakery.Application.Services;

public sealed record EmailContent(string Subject, string HtmlBody);

/// <summary>Builds the HTML bodies for transactional emails. All dynamic values are HTML-encoded.</summary>
public static class EmailTemplates
{
    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
    private static string Money(decimal amount) => $"₹{amount:N2}";

    public static EmailContent OrderForAdmin(Order order, string businessName) =>
        new($"New Bakery Order Received - {order.OrderNumber}",
            BuildOrderHtml(order, $"New order received: {order.OrderNumber}", includeCustomerContact: true));

    public static EmailContent OrderForCustomer(Order order, string businessName) =>
        new($"{businessName}: your order {order.OrderNumber} is confirmed",
            BuildOrderHtml(order, $"Thank you {order.CustomerNameSnapshot}! We have received your order {order.OrderNumber}.", includeCustomerContact: true));

    public static EmailContent PasswordReset(string fullName, string resetLink, string businessName) =>
        new($"{businessName}: reset your password",
            $"<html><body><p>Hello {E(fullName)},</p>" +
            "<p>We received a request to reset your password. Use the link below to choose a new one. " +
            "If you did not request this, you can ignore this email.</p>" +
            $"<p><a href=\"{E(resetLink)}\">Reset password</a></p></body></html>");

    private static string BuildOrderHtml(Order order, string heading, bool includeCustomerContact)
    {
        var address = AddressSnapshot.Deserialize(order.DeliveryAddressSnapshot)?.ToDisplayString() ?? string.Empty;
        var sb = new StringBuilder();
        sb.Append("<html><body style=\"font-family:Arial,sans-serif\">");
        sb.Append($"<h2>{E(heading)}</h2>");
        sb.Append($"<p><b>Order number:</b> {E(order.OrderNumber)}<br/>");
        sb.Append($"<b>Order date:</b> {order.OrderDate:dd MMM yyyy HH:mm} UTC<br/>");
        if (includeCustomerContact)
        {
            sb.Append($"<b>Customer:</b> {E(order.CustomerNameSnapshot)}<br/>");
            sb.Append($"<b>Email:</b> {E(order.CustomerEmailSnapshot)}<br/>");
            sb.Append($"<b>Mobile:</b> {E(order.CustomerMobileSnapshot)}<br/>");
        }
        sb.Append($"<b>Payment:</b> {E(order.PaymentMethod.ToString())} ({E(order.PaymentStatus.ToString())})</p>");
        sb.Append($"<p><b>Delivery address:</b> {E(address)}</p>");

        sb.Append("<table border=\"1\" cellpadding=\"6\" cellspacing=\"0\" style=\"border-collapse:collapse\">");
        sb.Append("<tr><th>Product</th><th>Qty</th><th>Unit price</th><th>Line total</th><th>Ingredients</th><th>Customisation</th><th>Special instructions</th></tr>");
        foreach (var item in order.Items)
        {
            var custom = ParseCustomisations(item.CustomisationDetails);
            sb.Append("<tr>");
            sb.Append($"<td>{E(item.ProductNameSnapshot)}</td><td>{item.Quantity}</td>");
            sb.Append($"<td>{E(Money(item.UnitPriceSnapshot))}</td><td>{E(Money(item.LineTotal))}</td>");
            sb.Append($"<td>{E(item.IngredientsSnapshot)}</td><td>{E(custom)}</td><td>{E(item.SpecialInstructions)}</td>");
            sb.Append("</tr>");
        }
        sb.Append("</table>");
        sb.Append($"<p>Subtotal: {E(Money(order.SubTotal))}<br/>Delivery: {E(Money(order.DeliveryCharge))}<br/>");
        sb.Append($"<b>Total: {E(Money(order.TotalAmount))}</b></p>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string ParseCustomisations(string json)
    {
        var selections = OrderMapping.ParseCustomisations(json);
        return selections.Count == 0 ? "-" : string.Join("; ", selections.Select(s => $"{s.Group}: {s.Option}"));
    }
}
