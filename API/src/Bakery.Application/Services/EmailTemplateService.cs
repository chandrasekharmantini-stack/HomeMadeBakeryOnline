using System.Text;
using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Application.Options;
using Bakery.Domain.Entities;
using Bakery.Domain.Enums;
using Microsoft.Extensions.Options;
using static Bakery.Application.Services.EmailHtml;

namespace Bakery.Application.Services;

public sealed record EmailContent(string Subject, string HtmlBody);

public sealed record OrderStatusChange(
    OrderStatus Previous,
    OrderStatus Current,
    DateTime ChangedAtUtc,
    string? Remarks,
    PaymentStatus? PreviousPaymentStatus = null,
    PaymentStatus? CurrentPaymentStatus = null);

public enum ProductEventKind
{
    Created,
    PriceChanged,
    AvailabilityChanged,
    StockUpdated
}

public sealed record ProductEmailModel(
    ProductEventKind Kind,
    string Name,
    string Unit,
    decimal Price,
    decimal? PreviousPrice,
    bool IsAvailable,
    int AvailableQuantity,
    int? PreviousQuantity,
    string? ImageUrl);

/// <summary>Renders the transactional emails. Templates are pure: they only format the data they are given.</summary>
public interface IEmailTemplateService
{
    EmailContent NewOrderForAdmin(Order order, IReadOnlyDictionary<int, string>? productImages);
    EmailContent CustomerRegisteredForAdmin(UserInfo customer);
    EmailContent CustomerEnquiryForAdmin(CustomerEnquiryRequest enquiry);
    EmailContent OrderCancelledForAdmin(Order order, OrderStatusChange change);
    EmailContent PaymentStatusChangedForAdmin(Order order, OrderStatusChange change);
    EmailContent OrderConfirmationForCustomer(Order order);
    EmailContent OrderConfirmed(Order order, OrderStatusChange change);
    EmailContent OrderPreparing(Order order, OrderStatusChange change);
    EmailContent OrderReady(Order order, OrderStatusChange change);
    EmailContent OrderOutForDelivery(Order order, OrderStatusChange change);
    EmailContent OrderDelivered(Order order, OrderStatusChange change);
    EmailContent OrderCancelled(Order order, OrderStatusChange change);

    /// <summary>Picks the template that matches <see cref="OrderStatusChange.Current"/>.</summary>
    EmailContent ForStatusChange(Order order, OrderStatusChange change);
    EmailContent OrderModified(Order order, OrderSnapshot before, string? reason, DateTime modifiedAtUtc);
    EmailContent CancellationRequestForAdmin(Order order, OrderChangeRequest request);
    EmailContent ModificationRequestForAdmin(Order order, OrderChangeRequest request);
    EmailContent RequestDecisionForCustomer(Order order, OrderChangeRequest request);
    EmailContent ProductUpdate(ProductEmailModel product, string customerName);
    EmailContent PasswordReset(string fullName, string resetLink);
}

public sealed class EmailTemplateService : IEmailTemplateService
{
    private const string Green = "#2E7D32";
    private const string Amber = "#C77700";
    private const string Blue = "#1565C0";
    private const string Red = "#B3261E";

    private readonly NotificationOptions _options;
    private readonly EmailHtml _html;

    public EmailTemplateService(IOptions<NotificationOptions> options)
    {
        _options = options.Value;
        _html = new EmailHtml(_options);
    }

    private enum Detail
    {
        Full,
        Compact
    }

    // ---------- Order placed ----------

    public EmailContent NewOrderForAdmin(Order order, IReadOnlyDictionary<int, string>? productImages)
    {
        var body = new StringBuilder();
        body.Append(Callout("A new customer order has been received. Please review the order and update its status through the Admin Dashboard.", Caramel));
        body.Append(SectionTitle("Customer information"));
        body.Append(Facts(
            ("Customer name", order.CustomerNameSnapshot),
            ("Customer email", order.CustomerEmailSnapshot),
            ("Mobile number", order.CustomerMobileSnapshot)));
        body.Append(SectionTitle("Order information"));
        body.Append(Facts(
            ("Order number", order.OrderNumber),
            ("Order date and time", _html.When(order.OrderDate)),
            ("Payment method", Humanize(order.PaymentMethod.ToString())),
            ("Payment status", Humanize(order.PaymentStatus.ToString())),
            ("Delivery address", AddressOf(order))));
        body.Append(SectionTitle("Items"));
        body.Append(ItemsTable(order.Items, Detail.Full, productImages));
        body.Append(Totals(order.SubTotal, order.DeliveryCharge, order.TotalAmount, "Total order amount"));
        body.Append(DashboardButton(order));

        return new($"New Bakery Order Received - {order.OrderNumber}",
            _html.Page($"New order received: {order.OrderNumber}", $"New order from {order.CustomerNameSnapshot}", body.ToString()));
    }

    public EmailContent CustomerRegisteredForAdmin(UserInfo customer)
    {
        var body = new StringBuilder();
        body.Append(Callout("A new customer account has been created.", Caramel));
        body.Append(Facts(
            ("Customer name", customer.FullName),
            ("Customer email", customer.Email),
            ("Mobile number", customer.MobileNumber)));
        body.Append(Button("Open admin dashboard", _options.FrontendBaseUrl.TrimEnd('/') + "/admin"));
        return new("New customer registration", _html.Page("New customer registration", customer.FullName, body.ToString()));
    }

    public EmailContent CustomerEnquiryForAdmin(CustomerEnquiryRequest enquiry)
    {
        var body = new StringBuilder();
        body.Append(Callout("A customer has sent a new enquiry.", Caramel));
        body.Append(Facts(
            ("Customer name", enquiry.FullName),
            ("Customer email", enquiry.Email),
            ("Phone", enquiry.Phone)));
        body.Append(SectionTitle("Enquiry"));
        body.Append(Callout(enquiry.Message, Blue));
        return new("New customer enquiry", _html.Page("New customer enquiry", enquiry.FullName, body.ToString()));
    }

    public EmailContent OrderCancelledForAdmin(Order order, OrderStatusChange change)
    {
        var body = new StringBuilder();
        body.Append(Callout("An order has been cancelled.", Red));
        body.Append(Facts(
            ("Order number", order.OrderNumber),
            ("Customer name", order.CustomerNameSnapshot),
            ("Customer email", order.CustomerEmailSnapshot),
            ("Cancelled on", _html.When(change.ChangedAtUtc)),
            ("Reason", change.Remarks),
            ("Payment status", Humanize((change.CurrentPaymentStatus ?? order.PaymentStatus).ToString()))));
        body.Append(DashboardButton(order));
        return new($"Order cancelled - {order.OrderNumber}",
            _html.Page($"Order cancelled: {order.OrderNumber}", "An order has been cancelled", body.ToString()));
    }

    public EmailContent PaymentStatusChangedForAdmin(Order order, OrderStatusChange change)
    {
        var previous = change.PreviousPaymentStatus!.Value;
        var current = change.CurrentPaymentStatus!.Value;
        var body = new StringBuilder();
        body.Append(Callout("The payment status for an order has changed.", Caramel));
        body.Append(Facts(
            ("Order number", order.OrderNumber),
            ("Customer name", order.CustomerNameSnapshot),
            ("Customer email", order.CustomerEmailSnapshot),
            ("Previous payment status", Humanize(previous.ToString())),
            ("New payment status", Humanize(current.ToString())),
            ("Updated on", _html.When(change.ChangedAtUtc)),
            ("Remarks", change.Remarks)));
        body.Append(DashboardButton(order));
        return new($"Payment status changed - {order.OrderNumber}",
            _html.Page($"Payment status changed: {order.OrderNumber}", "An order payment status changed", body.ToString()));
    }

    public EmailContent OrderConfirmationForCustomer(Order order)
    {
        var body = new StringBuilder();
        body.Append(Paragraph($"Hello {order.CustomerNameSnapshot},"));
        body.Append(Callout("Thank you for ordering from our Homemade Bakery! We have received your order and will update you once it is confirmed.", Green));
        body.Append(Facts(
            ("Order number", order.OrderNumber),
            ("Order date", _html.When(order.OrderDate)),
            ("Order status", Humanize(order.OrderStatus.ToString())),
            ("Delivery address", AddressOf(order))));
        body.Append(SectionTitle("Your items"));
        body.Append(ItemsTable(order.Items, Detail.Full, null));
        body.Append(Totals(order.SubTotal, order.DeliveryCharge, order.TotalAmount));
        body.Append(OrderLink(order, "View your order"));

        return new($"Your Homemade Bakery Order Has Been Received - {order.OrderNumber}",
            _html.Page("We have received your order", $"Order {order.OrderNumber} received", body.ToString()));
    }

    // ---------- Status changes ----------

    public EmailContent OrderConfirmed(Order order, OrderStatusChange change) =>
        StatusEmail(order, change, "Good news! Your bakery order has been confirmed.", Green);

    public EmailContent OrderPreparing(Order order, OrderStatusChange change) =>
        StatusEmail(order, change, "Your delicious homemade order is now being prepared.", Amber);

    public EmailContent OrderReady(Order order, OrderStatusChange change) =>
        StatusEmail(order, change, "Your order is ready.", Green);

    public EmailContent OrderOutForDelivery(Order order, OrderStatusChange change) =>
        StatusEmail(order, change, "Your order is on its way.", Blue);

    public EmailContent OrderDelivered(Order order, OrderStatusChange change) =>
        StatusEmail(order, change, "Your order has been delivered. Thank you for choosing our Homemade Bakery!", Green);

    public EmailContent OrderCancelled(Order order, OrderStatusChange change) =>
        StatusEmail(order, change, "Your order has been cancelled. Please review the cancellation details below.", Red, isCancellation: true);

    public EmailContent ForStatusChange(Order order, OrderStatusChange change) =>
        change.Current switch
        {
            OrderStatus.Confirmed => OrderConfirmed(order, change),
            OrderStatus.Preparing => OrderPreparing(order, change),
            OrderStatus.Ready => OrderReady(order, change),
            OrderStatus.OutForDelivery => OrderOutForDelivery(order, change),
            OrderStatus.Delivered => OrderDelivered(order, change),
            OrderStatus.Cancelled => OrderCancelled(order, change),
            _ => StatusEmail(order, change, "Your order is awaiting confirmation.", Amber)
        };

    private EmailContent StatusEmail(Order order, OrderStatusChange change, string message, string accent, bool isCancellation = false)
    {
        var body = new StringBuilder();
        body.Append(Paragraph($"Hello {order.CustomerNameSnapshot},"));
        body.Append(Callout(message, accent));
        body.Append(Facts(
            ("Order number", order.OrderNumber),
            ("Previous status", Humanize(change.Previous.ToString())),
            ("New status", Humanize(change.Current.ToString())),
            ("Payment status", Humanize((change.CurrentPaymentStatus ?? order.PaymentStatus).ToString())),
            ("Updated on", _html.When(change.ChangedAtUtc)),
            ("Delivery address", AddressOf(order)),
            ("Remarks from the bakery", change.Remarks)));

        if (isCancellation)
        {
            body.Append(SectionTitle("Cancellation details"));
            body.Append(Facts(
                ("Cancelled on", _html.When(change.ChangedAtUtc)),
                ("Reason", string.IsNullOrWhiteSpace(change.Remarks) ? "No reason was provided." : change.Remarks)));
        }

        body.Append(SectionTitle("Your items"));
        body.Append(ItemsTable(order.Items, Detail.Compact, null));
        body.Append(Totals(null, null, order.TotalAmount));
        body.Append(OrderLink(order, "View your order"));

        return new($"Your Bakery Order Status Updated - {order.OrderNumber}",
            _html.Page($"Order {Humanize(change.Current.ToString())}", message, body.ToString()));
    }

    // ---------- Admin modification ----------

    public EmailContent OrderModified(Order order, OrderSnapshot before, string? reason, DateTime modifiedAtUtc)
    {
        var after = OrderSnapshot.From(order);
        var body = new StringBuilder();
        body.Append(Paragraph($"Hello {order.CustomerNameSnapshot},"));
        body.Append(Callout("We have made changes to your order. Please review the previous and updated details below.", Caramel));
        body.Append(Facts(
            ("Order number", order.OrderNumber),
            ("Updated on", _html.When(modifiedAtUtc)),
            ("Order status", Humanize(order.OrderStatus.ToString())),
            ("Reason for the change", reason)));

        body.Append(SectionTitle("What changed"));
        body.Append($"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"font-size:13px;border:1px solid {Border}\">");
        body.Append($"<tr style=\"background:{Cream};color:{Chocolate}\"><th align=\"left\" style=\"padding:8px\">Item</th><th align=\"left\" style=\"padding:8px\">Previous</th><th align=\"left\" style=\"padding:8px\">Updated</th></tr>");
        if (!before.Lines.SequenceEqual(after.Lines))
        {
            body.Append(ChangeRow("Items", DescribeLines(before.Lines), DescribeLines(after.Lines)));
        }

        if (before.DeliveryAddress != after.DeliveryAddress)
        {
            body.Append(ChangeRow("Delivery address", before.DeliveryAddress, after.DeliveryAddress));
        }

        if (before.DeliveryCharge != after.DeliveryCharge)
        {
            body.Append(ChangeRow("Delivery charges", Money(before.DeliveryCharge), Money(after.DeliveryCharge)));
        }

        body.Append(ChangeRow("Total amount", Money(before.TotalAmount), Money(after.TotalAmount)));
        body.Append("</table>");

        body.Append(SectionTitle("Updated order"));
        body.Append(Facts(("Delivery address", AddressOf(order))));
        body.Append(ItemsTable(order.Items, Detail.Full, null));
        body.Append(Totals(order.SubTotal, order.DeliveryCharge, order.TotalAmount, "Updated total amount"));
        body.Append(OrderLink(order, "View your order"));

        return new($"Your Bakery Order Has Been Updated - {order.OrderNumber}",
            _html.Page("Your order has been updated", $"Order {order.OrderNumber} was updated", body.ToString()));
    }

    // ---------- Customer requests ----------

    public EmailContent CancellationRequestForAdmin(Order order, OrderChangeRequest request) =>
        RequestForAdmin(order, request,
            "A customer has asked to cancel this order. The order has NOT been cancelled; please review it and approve or reject the request.");

    public EmailContent ModificationRequestForAdmin(Order order, OrderChangeRequest request) =>
        RequestForAdmin(order, request,
            "A customer has asked to modify this order. The order has NOT been changed; please review it and approve or reject the request.");

    private EmailContent RequestForAdmin(Order order, OrderChangeRequest request, string message)
    {
        var body = new StringBuilder();
        body.Append(Callout(message, Caramel));
        body.Append(SectionTitle("Customer information"));
        body.Append(Facts(
            ("Customer name", order.CustomerNameSnapshot),
            ("Customer email", order.CustomerEmailSnapshot),
            ("Mobile number", order.CustomerMobileSnapshot)));
        body.Append(SectionTitle("Request"));
        body.Append(Facts(
            ("Request type", request.Type == OrderRequestType.Cancellation ? "Cancellation" : "Modification"),
            ("Request id", request.Id.ToString()),
            ("Order number", order.OrderNumber),
            ("Request date and time", _html.When(request.CreatedAt)),
            ("Customer's reason", request.Reason),
            ("Requested changes", request.RequestedChanges)));
        body.Append(SectionTitle("Existing order details"));
        body.Append(Facts(
            ("Order status", Humanize(order.OrderStatus.ToString())),
            ("Order date", _html.When(order.OrderDate)),
            ("Delivery address", AddressOf(order))));
        body.Append(ItemsTable(order.Items, Detail.Full, null));
        body.Append(Totals(order.SubTotal, order.DeliveryCharge, order.TotalAmount));
        body.Append(DashboardButton(order));

        return new($"Customer Order Update Request - {order.OrderNumber}",
            _html.Page($"Order {request.Type} request: {order.OrderNumber}", $"{order.CustomerNameSnapshot} sent a request", body.ToString()));
    }

    public EmailContent RequestDecisionForCustomer(Order order, OrderChangeRequest request)
    {
        var approved = request.Status == OrderRequestStatus.Approved;
        var kind = request.Type == OrderRequestType.Cancellation ? "cancellation" : "modification";
        var decision = approved ? "Approved" : "Rejected";

        var message = (request.Type, approved) switch
        {
            (OrderRequestType.Cancellation, true) => "Your cancellation request has been approved and your order has been cancelled.",
            (OrderRequestType.Cancellation, false) => "We are unable to cancel your order. Your cancellation request has been rejected and your order will continue as planned.",
            (OrderRequestType.Modification, true) => "Your modification request has been approved. We will update your order and send you the updated details.",
            _ => "We are unable to make the requested changes. Your modification request has been rejected and your order remains unchanged."
        };

        var body = new StringBuilder();
        body.Append(Paragraph($"Hello {order.CustomerNameSnapshot},"));
        body.Append(Callout(message, approved ? Green : Red));
        body.Append(Facts(
            ("Order number", order.OrderNumber),
            ("Request type", kind == "cancellation" ? "Cancellation" : "Modification"),
            ("Decision", decision),
            ("Decided on", request.DecidedAt.HasValue ? _html.When(request.DecidedAt.Value) : null),
            ("Remarks from the bakery", request.AdminRemarks),
            ("Your request", request.Reason),
            ("Requested changes", request.RequestedChanges),
            ("Current order status", Humanize(order.OrderStatus.ToString())),
            ("Delivery address", AddressOf(order))));
        body.Append(SectionTitle("Your items"));
        body.Append(ItemsTable(order.Items, Detail.Compact, null));
        body.Append(Totals(null, null, order.TotalAmount));
        body.Append(OrderLink(order, "View your order"));

        return new($"Your Bakery Order {char.ToUpperInvariant(kind[0])}{kind[1..]} Request {decision} - {order.OrderNumber}",
            _html.Page($"Your {kind} request was {decision.ToLowerInvariant()}", message, body.ToString()));
    }

    // ---------- Product updates and account ----------

    public EmailContent ProductUpdate(ProductEmailModel product, string customerName)
    {
        var (subject, message) = product.Kind switch
        {
            ProductEventKind.Created => ($"New at {_html.BusinessName}: {product.Name}", $"We have added a new treat: {product.Name}."),
            ProductEventKind.PriceChanged => ($"Price update: {product.Name}", $"The price of {product.Name} has changed."),
            ProductEventKind.AvailabilityChanged when product.IsAvailable =>
                ($"{product.Name} is available again", $"Good news! {product.Name} is available to order again."),
            ProductEventKind.AvailabilityChanged =>
                ($"{product.Name} is currently unavailable", $"{product.Name} is currently unavailable. We will let you know when it is back."),
            _ => ($"Stock update: {product.Name}", $"The stock of {product.Name} has been updated.")
        };

        var body = new StringBuilder();
        body.Append(Paragraph($"Hello {customerName},"));
        body.Append(Callout(message, Caramel));
        if (!string.IsNullOrWhiteSpace(product.ImageUrl))
        {
            body.Append($"<p style=\"margin:0 0 16px 0\"><img src=\"{E(product.ImageUrl)}\" alt=\"{E(product.Name)}\" width=\"240\" style=\"max-width:100%;border-radius:8px;border:1px solid {Border}\"></p>");
        }

        body.Append(Facts(
            ("Product", product.Name),
            ("Price", product.PreviousPrice.HasValue && product.PreviousPrice != product.Price
                ? $"{Money(product.Price)} per {product.Unit} (was {Money(product.PreviousPrice.Value)})"
                : $"{Money(product.Price)} per {product.Unit}"),
            ("Availability", product.IsAvailable && product.AvailableQuantity > 0 ? "Available" : "Unavailable"),
            ("In stock", product.IsAvailable ? product.AvailableQuantity.ToString() : null)));
        body.Append(Button("Visit our bakery", _options.FrontendBaseUrl.TrimEnd('/')));

        return new(subject, _html.Page(subject, message, body.ToString(),
            "You are receiving this email because you opted in to product updates. You can turn these emails off in your account preferences."));
    }

    public EmailContent PasswordReset(string fullName, string resetLink)
    {
        var body = new StringBuilder();
        body.Append(Paragraph($"Hello {fullName},"));
        body.Append(Paragraph("We received a request to reset your password. Use the button below to choose a new one. If you did not request this, you can ignore this email."));
        body.Append(Button("Reset password", resetLink));

        return new($"{_html.BusinessName}: reset your password",
            _html.Page("Reset your password", "Reset your password", body.ToString()));
    }

    // ---------- Shared blocks ----------

    private string ItemsTable(IEnumerable<OrderItem> items, Detail detail, IReadOnlyDictionary<int, string>? images)
    {
        var sb = new StringBuilder($"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"font-size:13px;border:1px solid {Border};border-collapse:collapse\">");
        sb.Append($"<tr style=\"background:{Cream};color:{Chocolate}\">");
        sb.Append("<th align=\"left\" style=\"padding:8px\">Product</th><th align=\"center\" style=\"padding:8px\">Qty</th>");
        sb.Append("<th align=\"right\" style=\"padding:8px\">Unit price</th><th align=\"right\" style=\"padding:8px\">Line total</th></tr>");

        foreach (var item in items)
        {
            sb.Append($"<tr style=\"border-top:1px solid {Border}\"><td valign=\"top\" style=\"padding:10px 8px\">");
            if (images is not null && images.TryGetValue(item.ProductId, out var url))
            {
                sb.Append($"<img src=\"{E(url)}\" alt=\"\" width=\"56\" height=\"56\" style=\"float:left;margin:0 10px 0 0;border-radius:6px;object-fit:cover\">");
            }

            sb.Append($"<div style=\"font-weight:bold;color:{Chocolate}\">{E(item.ProductNameSnapshot)}</div>");
            foreach (var line in DetailLines(item, detail))
            {
                sb.Append($"<div style=\"color:{Muted};margin-top:2px\">{E(line)}</div>");
            }

            sb.Append("</td>");
            sb.Append($"<td align=\"center\" valign=\"top\" style=\"padding:10px 8px\">{item.Quantity}</td>");
            sb.Append($"<td align=\"right\" valign=\"top\" style=\"padding:10px 8px\">{E(Money(item.UnitPriceSnapshot))}</td>");
            sb.Append($"<td align=\"right\" valign=\"top\" style=\"padding:10px 8px\">{E(Money(item.LineTotal))}</td></tr>");
        }

        return sb.Append("</table>").ToString();
    }

    private static IEnumerable<string> DetailLines(OrderItem item, Detail detail)
    {
        if (detail == Detail.Compact) yield break;

        if (!string.IsNullOrWhiteSpace(item.IngredientsSnapshot)) yield return $"Ingredients: {item.IngredientsSnapshot}";

        foreach (var selection in OrderMapping.ParseCustomisations(item.CustomisationDetails))
        {
            // Egg preference (Eggless / With Egg) is called out explicitly; other choices keep their group name.
            yield return selection.Group.Contains("egg", StringComparison.OrdinalIgnoreCase)
                ? $"Egg preference: {selection.Option}"
                : $"{selection.Group}: {selection.Option}";
        }

        if (!string.IsNullOrWhiteSpace(item.SpecialInstructions)) yield return $"Special instructions: {item.SpecialInstructions}";
    }

    private static string ChangeRow(string label, string previous, string updated) =>
        $"<tr style=\"border-top:1px solid {Border}\"><td valign=\"top\" style=\"padding:8px;color:{Muted}\">{E(label)}</td>" +
        $"<td valign=\"top\" style=\"padding:8px\">{E(previous)}</td><td valign=\"top\" style=\"padding:8px;font-weight:bold\">{E(updated)}</td></tr>";

    private static string DescribeLines(IEnumerable<OrderLineSnapshot> lines) =>
        string.Join(" | ", lines.Select(l =>
            $"{l.Quantity} x {l.ProductName} @ {Money(l.UnitPrice)}" + (string.IsNullOrWhiteSpace(l.Details) ? string.Empty : $" ({l.Details})")));

    private static string AddressOf(Order order) =>
        AddressSnapshot.Deserialize(order.DeliveryAddressSnapshot)?.ToDisplayString() ?? string.Empty;

    private static string Humanize(string pascal)
    {
        var sb = new StringBuilder();
        foreach (var ch in pascal)
        {
            if (char.IsUpper(ch) && sb.Length > 0) sb.Append(' ');
            sb.Append(ch);
        }

        return sb.ToString();
    }

    private string OrderLink(Order order, string label) =>
        Button(label, $"{_options.FrontendBaseUrl.TrimEnd('/')}/orders/{order.Id}");

    private string DashboardButton(Order order) =>
        Button("Open in Admin Dashboard", $"{_options.FrontendBaseUrl.TrimEnd('/')}/admin/orders/{order.Id}");
}
