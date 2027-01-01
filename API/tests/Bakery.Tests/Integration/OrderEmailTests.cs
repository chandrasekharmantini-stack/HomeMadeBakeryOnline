using System.Net;
using Bakery.Application.Abstractions;
using Bakery.Application.Dtos;
using Bakery.Application.Services;
using Bakery.Domain.Enums;
using Bakery.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bakery.Tests.Integration;

/// <summary>End-to-end tests of the two-way email notification system (customer events, admin actions, requests, products).</summary>
public class OrderEmailTests : IClassFixture<BakeryApiFactory>
{
    private readonly BakeryApiFactory _factory;

    public OrderEmailTests(BakeryApiFactory factory) => _factory = factory;

    private sealed record Placed(HttpClient Customer, AuthResponse Auth, OrderDto Order, ProductDto Product);

    private async Task DrainAsync()
    {
        while (await _factory.DispatchOutboxAsync() > 0)
        {
        }
    }

    private List<SentEmail> MailsFor(OrderDto order) =>
        _factory.Email.Sent.Where(m => m.Subject.Contains(order.OrderNumber)).ToList();

    private async Task<Placed> PlaceOrderAsync(
        HttpClient admin, string name, int quantity = 2, decimal price = 100m, int stock = 20, string? instructions = "Write Happy Birthday")
    {
        var product = await TestData.CreateProductAsync(admin, name, price: price, quantity: stock,
            ingredients: new List<string> { "Wheat flour", "Butter", "Cocoa" });
        var egg = await TestData.AddGroupAsync(admin, product.Id, "Egg preference", true, "Eggless", "With Egg");
        var (customer, auth) = await _factory.RegisterCustomerAsync();

        var address = await (await customer.PostJsonAsync("/api/addresses",
            new SaveAddressRequest("12 Park Street", "Flat 4B", "Kolkata", "West Bengal", "700016", "Near Metro", AddressType.Home, true)))
            .ReadAsync<AddressDto>();
        await customer.PostJsonAsync("/api/cart/items",
            new AddCartItemRequest(product.Id, quantity, new List<int> { egg.Options[0].Id }, instructions));

        var response = await customer.PostJsonAsync("/api/orders", new PlaceOrderRequest(address!.Id));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return new Placed(customer, auth, (await response.ReadAsync<OrderDto>())!, product);
    }

    private static Task<HttpResponseMessage> SetStatusAsync(HttpClient admin, OrderDto order, OrderStatus status, string? remarks = null) =>
        admin.PutJsonAsync($"/api/admin/orders/{order.Id}/status", new UpdateOrderStatusRequest(status, remarks));

    private Task<int> StockAsync(int productId) =>
        _factory.WithDbAsync(db => db.Products.Where(p => p.Id == productId).Select(p => p.AvailableQuantity).SingleAsync());

    // ---------- 1 & 2: customer places an order ----------

    [Fact]
    public async Task PlacingAnOrder_SendsAdminNotification_WithEverythingTheAdminNeeds()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Admin Mail Cake", quantity: 2, price: 150m);
        await DrainAsync();

        var mail = Assert.Single(MailsFor(p.Order), m => m.To == BakeryApiFactory.AdminEmail);
        Assert.Equal($"New Bakery Order Received - {p.Order.OrderNumber}", mail.Subject);
        Assert.Contains("A new customer order has been received. Please review the order and update its status through the Admin Dashboard.", mail.Body);

        foreach (var expected in new[]
                 {
                     p.Auth.User.FullName, p.Auth.User.Email, p.Auth.User.MobileNumber, p.Order.OrderNumber,
                     "Admin Mail Cake", "Wheat flour, Butter, Cocoa", "Egg preference: Eggless", "Write Happy Birthday",
                     "12 Park Street", "Kolkata", "150.00", "300.00", "40.00", "340.00",
                     "Cash On Delivery", "Pending", "Subtotal", "Delivery charges", "Total order amount"
                 })
        {
            Assert.Contains(expected, mail.Body);
        }

        // Branding and responsive markup.
        Assert.Contains("#FFF8EE", mail.Body);
        Assert.Contains("#4E2A1E", mail.Body);
        Assert.Contains("max-width:620px", mail.Body);
    }

    [Fact]
    public async Task PlacingAnOrder_SendsConfirmationToTheAuthenticatedCustomer_Only()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Customer Mail Cake");
        await DrainAsync();

        var mail = Assert.Single(MailsFor(p.Order), m => m.To == p.Auth.User.Email);
        Assert.Equal($"Your Homemade Bakery Order Has Been Received - {p.Order.OrderNumber}", mail.Subject);
        Assert.Contains("Thank you for ordering from our Homemade Bakery! We have received your order and will update you once it is confirmed.", mail.Body);
        foreach (var expected in new[]
                 {
                     p.Auth.User.FullName, p.Order.OrderNumber, "Customer Mail Cake", "Wheat flour, Butter, Cocoa",
                     "Egg preference: Eggless", "Write Happy Birthday", "12 Park Street", "240.00", "Pending"
                 })
        {
            Assert.Contains(expected, mail.Body);
        }

        Assert.Equal(2, MailsFor(p.Order).Count);
    }

    [Fact]
    public async Task OrderEmails_AreRecordedWithRecipientTypeStatusAndOrderId()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Log Cake");
        await DrainAsync();

        var rows = await _factory.WithDbAsync(db => db.EmailNotifications.Where(e => e.OrderId == p.Order.Id).ToListAsync());
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.Equal(EmailStatus.Sent, r.Status);
            Assert.Equal(1, r.AttemptCount);
            Assert.NotNull(r.SentAt);
        });
        Assert.Contains(rows, r => r.RecipientType == EmailRecipientType.Admin && r.RecipientEmail == BakeryApiFactory.AdminEmail);
        Assert.Contains(rows, r => r.RecipientType == EmailRecipientType.Customer && r.RecipientEmail == p.Auth.User.Email);
    }

    // ---------- 3, 4, 5: admin changes the status ----------

    [Theory]
    [InlineData(OrderStatus.Confirmed, "Good news! Your bakery order has been confirmed.")]
    [InlineData(OrderStatus.Preparing, "Your delicious homemade order is now being prepared.")]
    [InlineData(OrderStatus.Ready, "Your order is ready.")]
    [InlineData(OrderStatus.OutForDelivery, "Your order is on its way.")]
    [InlineData(OrderStatus.Delivered, "Your order has been delivered. Thank you for choosing our Homemade Bakery!")]
    public async Task StatusUpdate_EmailsTheCustomer_WithTheMessageForThatStatus(OrderStatus target, string message)
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, $"Status {target} Cake");
        await DrainAsync();

        var path = new[] { OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery, OrderStatus.Delivered };
        var previous = OrderStatus.Pending;
        foreach (var step in path.TakeWhile(s => s <= target))
        {
            previous = step == path[0] ? OrderStatus.Pending : path[Array.IndexOf(path, step) - 1];
            var remarks = step == target ? "Packed with care" : null;
            Assert.Equal(HttpStatusCode.OK, (await SetStatusAsync(admin, p.Order, step, remarks)).StatusCode);
            await DrainAsync();
        }

        var mail = Assert.Single(MailsFor(p.Order), m => m.Subject.StartsWith("Your Bakery Order Status Updated") && m.Body.Contains(message));
        Assert.Equal(p.Auth.User.Email, mail.To);
        Assert.Equal($"Your Bakery Order Status Updated - {p.Order.OrderNumber}", mail.Subject);
        foreach (var expected in new[]
                 {
                     p.Auth.User.FullName, p.Order.OrderNumber, Humanize(previous), Humanize(target), "Updated on",
                     "Packed with care", "12 Park Street", "240.00", ">2</td>"
                 })
        {
            Assert.Contains(expected, mail.Body);
        }

        if (target == OrderStatus.Delivered)
        {
            Assert.Contains("Payment status:", mail.Body);
            Assert.Contains("Paid", mail.Body);
            Assert.Single(MailsFor(p.Order), m =>
                m.To == BakeryApiFactory.AdminEmail && m.Subject.StartsWith("Payment status changed"));
        }
    }

    private static string Humanize(OrderStatus status) =>
        status == OrderStatus.OutForDelivery ? "Out For Delivery" : status.ToString();

    [Fact]
    public async Task CancellingAnOrder_EmailsTheCustomerTheCancellationDetails_AndReturnsStock()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Cancel Mail Cake", quantity: 3);
        Assert.Equal(17, await StockAsync(p.Product.Id));
        await DrainAsync();

        Assert.Equal(HttpStatusCode.OK, (await SetStatusAsync(admin, p.Order, OrderStatus.Cancelled, "Out of cocoa")).StatusCode);
        await DrainAsync();

        var mail = Assert.Single(MailsFor(p.Order), m => m.Subject.StartsWith("Your Bakery Order Status Updated"));
        Assert.Equal(p.Auth.User.Email, mail.To);
        Assert.Contains("Your order has been cancelled. Please review the cancellation details below.", mail.Body);
        Assert.Contains("Cancellation details", mail.Body);
        Assert.Contains("Out of cocoa", mail.Body);
        Assert.Single(MailsFor(p.Order), m =>
            m.To == BakeryApiFactory.AdminEmail && m.Subject.StartsWith("Order cancelled"));
        Assert.Single(MailsFor(p.Order), m =>
            m.To == BakeryApiFactory.AdminEmail && m.Subject.StartsWith("Payment status changed"));
        Assert.Equal(20, await StockAsync(p.Product.Id));
    }

    [Fact]
    public async Task StatusChanges_AreRecordedInTheOrderAuditTrail()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "History Cake");
        await SetStatusAsync(admin, p.Order, OrderStatus.Confirmed, "Looks good");

        var history = (await (await admin.GetAsync($"/api/admin/orders/{p.Order.Id}/history")).ReadAsync<List<OrderStatusHistoryDto>>())!;
        Assert.Equal(2, history.Count);
        Assert.Null(history[0].PreviousStatus);
        Assert.Equal(OrderStatus.Pending, history[0].NewStatus);
        Assert.Equal(p.Auth.User.Email, history[0].ChangedBy);
        Assert.Equal(OrderStatus.Pending, history[1].PreviousStatus);
        Assert.Equal(OrderStatus.Confirmed, history[1].NewStatus);
        Assert.Equal(BakeryApiFactory.AdminEmail, history[1].ChangedBy);
        Assert.Equal("Looks good", history[1].Remarks);
    }

    // ---------- 6: admin modifies an order ----------

    [Fact]
    public async Task AdminModification_EmailsPreviousAndUpdatedDetails_AdjustsStock_AndIsAudited()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Modify Cake", quantity: 2, price: 100m);
        var extra = await TestData.CreateProductAsync(admin, "Modify Extra Cookies", price: 50m, quantity: 10);
        await DrainAsync();
        var line = p.Order.Items.Single();

        var response = await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}", new UpdateOrderRequest(
            new List<UpdateOrderItemRequest>
            {
                new(line.Id, null, 3, "No candles please", null),
                new(null, extra.Id, 2, null, null)
            },
            new SaveAddressRequest("99 New Road", null, "Kolkata", "West Bengal", "700017", null, AddressType.Work, false),
            0m,
            "Customer phoned to change the order"));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.ReadAsync<OrderDto>())!;
        Assert.Equal(400m, updated.TotalAmount);   // 3 x 100 + 2 x 50, delivery waived
        Assert.Equal(17, await StockAsync(p.Product.Id));
        Assert.Equal(8, await StockAsync(extra.Id));

        await DrainAsync();
        var mail = Assert.Single(MailsFor(p.Order), m => m.Subject.StartsWith("Your Bakery Order Has Been Updated"));
        Assert.Equal(p.Auth.User.Email, mail.To);
        Assert.Equal($"Your Bakery Order Has Been Updated - {p.Order.OrderNumber}", mail.Subject);
        foreach (var expected in new[]
                 {
                     p.Order.OrderNumber, "Previous", "Updated", "Customer phoned to change the order", "Modify Extra Cookies",
                     "No candles please", "12 Park Street", "99 New Road", "240.00", "400.00", "Pending", "Delivery charges"
                 })
        {
            Assert.Contains(expected, mail.Body);
        }

        // The same edit again changes nothing: no second email, no stock movement.
        var repeat = await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}", new UpdateOrderRequest(
            new List<UpdateOrderItemRequest> { new(line.Id, null, 3, "No candles please", null), new(updated.Items[1].Id, null, 2, null, null) },
            null, 0m, "Customer phoned to change the order"));
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        await DrainAsync();
        Assert.Single(MailsFor(p.Order), m => m.Subject.StartsWith("Your Bakery Order Has Been Updated"));
        Assert.Equal(17, await StockAsync(p.Product.Id));

        var history = (await (await admin.GetAsync($"/api/admin/orders/{p.Order.Id}/history")).ReadAsync<List<OrderStatusHistoryDto>>())!;
        var edit = Assert.Single(history, h => h.PreviousStatus == h.NewStatus);
        Assert.Equal("Customer phoned to change the order", edit.Remarks);
    }

    [Fact]
    public async Task AdminModification_RemovingALine_ReturnsItsStock()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Swap Cake", quantity: 4);
        var other = await TestData.CreateProductAsync(admin, "Swap Replacement", price: 60m, quantity: 10);
        Assert.Equal(16, await StockAsync(p.Product.Id));

        var response = await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}", new UpdateOrderRequest(
            new List<UpdateOrderItemRequest> { new(null, other.Id, 1, null, null) }, null, null, "Customer changed their mind"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(20, await StockAsync(p.Product.Id));
        Assert.Equal(9, await StockAsync(other.Id));
        Assert.Equal(100m, (await response.ReadAsync<OrderDto>())!.TotalAmount);   // 60 + 40 delivery
    }

    [Fact]
    public async Task AdminModification_RejectsInvalidEdits_WithoutChangingOrSendingAnything()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Invalid Edit Cake", quantity: 2, stock: 5);
        var line = p.Order.Items.Single();
        await DrainAsync();
        var mailsBefore = MailsFor(p.Order).Count;

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}",
            new UpdateOrderRequest(null, null, null, "nothing"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}",
            new UpdateOrderRequest(new List<UpdateOrderItemRequest>(), null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}",
            new UpdateOrderRequest(new List<UpdateOrderItemRequest> { new(99999, null, 1, null, null) }, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}",
            new UpdateOrderRequest(null, null, -5m, null))).StatusCode);

        // Asking for more than the remaining stock (3 left) is a conflict and rolls everything back.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}",
            new UpdateOrderRequest(new List<UpdateOrderItemRequest> { new(line.Id, null, 9, null, null) }, null, null, null))).StatusCode);

        // A new product line must satisfy the product's required customisation (egg preference).
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}",
            new UpdateOrderRequest(new List<UpdateOrderItemRequest> { new(line.Id, null, 2, null, null), new(null, p.Product.Id, 1, null, null) }, null, null, null))).StatusCode);

        var unchanged = (await (await admin.GetAsync($"/api/admin/orders/{p.Order.Id}")).ReadAsync<OrderDto>())!;
        Assert.Equal(p.Order.TotalAmount, unchanged.TotalAmount);
        Assert.Equal(3, await StockAsync(p.Product.Id));
        await DrainAsync();
        Assert.Equal(mailsBefore, MailsFor(p.Order).Count);
    }

    [Fact]
    public async Task FinishedOrders_CannotBeModified()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Finished Cake");
        await SetStatusAsync(admin, p.Order, OrderStatus.Cancelled);

        var response = await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}", new UpdateOrderRequest(null, null, 10m, null));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    // ---------- 7, 8: customer requests ----------

    [Fact]
    public async Task CancellationRequest_EmailsTheAdmin_AndDoesNotCancelTheOrder()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Request Cancel Cake");
        await DrainAsync();

        var response = await p.Customer.PostJsonAsync($"/api/orders/{p.Order.Id}/cancellation-request",
            new SubmitOrderRequestRequest("I ordered by mistake", null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var request = (await response.ReadAsync<OrderRequestDto>())!;
        Assert.Equal(OrderRequestType.Cancellation, request.Type);
        Assert.Equal(OrderRequestStatus.Pending, request.Status);
        await DrainAsync();

        var mail = Assert.Single(MailsFor(p.Order), m => m.Subject.StartsWith("Customer Order Update Request"));
        Assert.Equal(BakeryApiFactory.AdminEmail, mail.To);
        Assert.Equal($"Customer Order Update Request - {p.Order.OrderNumber}", mail.Subject);
        foreach (var expected in new[]
                 {
                     p.Auth.User.FullName, p.Auth.User.Email, p.Auth.User.MobileNumber, p.Order.OrderNumber, "Cancellation",
                     "I ordered by mistake", "Request date and time", "Request Cancel Cake", "240.00", "Existing order details"
                 })
        {
            Assert.Contains(expected, mail.Body);
        }

        var order = (await (await p.Customer.GetAsync($"/api/orders/{p.Order.Id}")).ReadAsync<OrderDto>())!;
        Assert.Equal(OrderStatus.Pending, order.OrderStatus);
        Assert.Equal(18, await StockAsync(p.Product.Id));
    }

    [Fact]
    public async Task ModificationRequest_EmailsTheAdmin_WithTheRequestedChanges()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Request Modify Cake");
        await DrainAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await p.Customer.PostJsonAsync($"/api/orders/{p.Order.Id}/modification-request",
            new SubmitOrderRequestRequest("Different address", null))).StatusCode);

        var response = await p.Customer.PostJsonAsync($"/api/orders/{p.Order.Id}/modification-request",
            new SubmitOrderRequestRequest("Need it earlier", "Please deliver to 5 Lake Road instead, and make it 3 cakes"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        await DrainAsync();

        var mail = Assert.Single(MailsFor(p.Order), m => m.Subject.StartsWith("Customer Order Update Request"));
        Assert.Equal(BakeryApiFactory.AdminEmail, mail.To);
        Assert.Contains("Modification", mail.Body);
        Assert.Contains("Need it earlier", mail.Body);
        Assert.Contains("5 Lake Road", mail.Body);
        Assert.Equal(OrderStatus.Pending, (await (await p.Customer.GetAsync($"/api/orders/{p.Order.Id}")).ReadAsync<OrderDto>())!.OrderStatus);
    }

    [Fact]
    public async Task DuplicateRequests_OtherCustomersAndFinishedOrders_AreRejected()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Duplicate Request Cake");
        var body = new SubmitOrderRequestRequest("Changed my mind", null);
        var url = $"/api/orders/{p.Order.Id}/cancellation-request";

        Assert.Equal(HttpStatusCode.Created, (await p.Customer.PostJsonAsync(url, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await p.Customer.PostJsonAsync(url, body)).StatusCode);
        await DrainAsync();
        Assert.Single(MailsFor(p.Order), m => m.Subject.StartsWith("Customer Order Update Request"));

        var (stranger, _) = await _factory.RegisterCustomerAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostJsonAsync(url, body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/orders/{p.Order.Id}/requests")).StatusCode);

        await SetStatusAsync(admin, p.Order, OrderStatus.Cancelled);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await p.Customer.PostJsonAsync($"/api/orders/{p.Order.Id}/modification-request", new SubmitOrderRequestRequest("x", "y"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await p.Customer.PostJsonAsync(url, new SubmitOrderRequestRequest("", null))).StatusCode);
    }

    [Fact]
    public async Task ApprovingACancellationRequest_CancelsTheOrder_AndSendsOneDecisionEmail()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Approve Cake", quantity: 2);
        var request = (await (await p.Customer.PostJsonAsync($"/api/orders/{p.Order.Id}/cancellation-request",
            new SubmitOrderRequestRequest("Plans changed", null))).ReadAsync<OrderRequestDto>())!;
        await DrainAsync();

        var listed = (await (await admin.GetAsync($"/api/admin/orders/{p.Order.Id}/requests")).ReadAsync<List<OrderRequestDto>>())!;
        Assert.Equal(request.Id, Assert.Single(listed).Id);

        var decide = await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}/requests/{request.Id}",
            new DecideOrderRequestRequest(OrderRequestStatus.Approved, "No problem, sorry to see you go"));
        Assert.Equal(HttpStatusCode.OK, decide.StatusCode);
        Assert.Equal(OrderRequestStatus.Approved, (await decide.ReadAsync<OrderRequestDto>())!.Status);
        await DrainAsync();

        var order = (await (await admin.GetAsync($"/api/admin/orders/{p.Order.Id}")).ReadAsync<OrderDto>())!;
        Assert.Equal(OrderStatus.Cancelled, order.OrderStatus);
        Assert.Equal(20, await StockAsync(p.Product.Id));

        var decisions = MailsFor(p.Order).Where(m => m.To == p.Auth.User.Email && m.Subject.Contains("Request")).ToList();
        var mail = Assert.Single(decisions);
        Assert.Equal($"Your Bakery Order Cancellation Request Approved - {p.Order.OrderNumber}", mail.Subject);
        Assert.Contains("approved", mail.Body);
        Assert.Contains("No problem, sorry to see you go", mail.Body);
        Assert.Contains("Plans changed", mail.Body);
        Assert.DoesNotContain(MailsFor(p.Order), m => m.Subject.StartsWith("Your Bakery Order Status Updated"));

        // A decision is final: repeating it is a conflict and sends nothing.
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}/requests/{request.Id}",
            new DecideOrderRequestRequest(OrderRequestStatus.Rejected, null))).StatusCode);
        await DrainAsync();
        Assert.Single(MailsFor(p.Order).Where(m => m.To == p.Auth.User.Email && m.Subject.Contains("Request")));

        var history = (await (await admin.GetAsync($"/api/admin/orders/{p.Order.Id}/history")).ReadAsync<List<OrderStatusHistoryDto>>())!;
        Assert.Contains(history, h => h.NewStatus == OrderStatus.Cancelled && h.ChangedBy == BakeryApiFactory.AdminEmail
                                      && h.Remarks!.Contains("request"));
    }

    [Fact]
    public async Task RejectingARequest_LeavesTheOrderUntouched_AndTellsTheCustomer()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Reject Cake");
        var request = (await (await p.Customer.PostJsonAsync($"/api/orders/{p.Order.Id}/modification-request",
            new SubmitOrderRequestRequest("Different flavour", "Make it vanilla"))).ReadAsync<OrderRequestDto>())!;
        await DrainAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}/requests/{request.Id}",
            new DecideOrderRequestRequest(OrderRequestStatus.Pending, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}/requests/99999",
            new DecideOrderRequestRequest(OrderRequestStatus.Rejected, null))).StatusCode);

        var decide = await admin.PutJsonAsync($"/api/admin/orders/{p.Order.Id}/requests/{request.Id}",
            new DecideOrderRequestRequest(OrderRequestStatus.Rejected, "The batch is already baked"));
        Assert.Equal(HttpStatusCode.OK, decide.StatusCode);
        await DrainAsync();

        var mail = Assert.Single(MailsFor(p.Order), m => m.To == p.Auth.User.Email && m.Subject.Contains("Request Rejected"));
        Assert.Equal($"Your Bakery Order Modification Request Rejected - {p.Order.OrderNumber}", mail.Subject);
        Assert.Contains("The batch is already baked", mail.Body);
        Assert.Equal(OrderStatus.Pending, (await (await admin.GetAsync($"/api/admin/orders/{p.Order.Id}")).ReadAsync<OrderDto>())!.OrderStatus);

        var mine = (await (await p.Customer.GetAsync($"/api/orders/{p.Order.Id}/requests")).ReadAsync<List<OrderRequestDto>>())!;
        Assert.Equal(OrderRequestStatus.Rejected, Assert.Single(mine).Status);
    }

    // ---------- 9, 10, 11: reliability and duplicates ----------

    [Fact]
    public async Task FailedStatusEmail_IsRetried_WithoutLosingTheStatusChange_OrSendingTwice()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Retry Status Cake");
        await DrainAsync();

        _factory.Email.ShouldFail = true;
        try
        {
            Assert.Equal(HttpStatusCode.OK, (await SetStatusAsync(admin, p.Order, OrderStatus.Confirmed)).StatusCode);
            await _factory.DispatchOutboxAsync();
        }
        finally
        {
            _factory.Email.ShouldFail = false;
        }

        // The status change is saved even though SMTP is down.
        Assert.Equal(OrderStatus.Confirmed, (await (await admin.GetAsync($"/api/admin/orders/{p.Order.Id}")).ReadAsync<OrderDto>())!.OrderStatus);
        var failed = await _factory.WithDbAsync(db => db.EmailNotifications
            .SingleAsync(e => e.OrderId == p.Order.Id && e.NotificationType == EmailNotificationType.OrderConfirmed));
        Assert.Equal(EmailStatus.Pending, failed.Status);
        Assert.Equal(1, failed.AttemptCount);
        Assert.Contains("SMTP down", failed.ErrorMessage);

        await Task.Delay(1500);
        await DrainAsync();
        await DrainAsync();
        Assert.Single(MailsFor(p.Order), m => m.Subject.StartsWith("Your Bakery Order Status Updated"));
    }

    [Fact]
    public async Task RepeatingTheSameStatus_IsRejected_AndNeverQueuesAnotherEmail()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Repeat Status Cake");

        Assert.Equal(HttpStatusCode.OK, (await SetStatusAsync(admin, p.Order, OrderStatus.Confirmed)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await SetStatusAsync(admin, p.Order, OrderStatus.Confirmed)).StatusCode);
        await DrainAsync();

        Assert.Single(MailsFor(p.Order), m => m.Subject.StartsWith("Your Bakery Order Status Updated"));
        Assert.Equal(1, await _factory.WithDbAsync(db => db.EmailNotifications
            .CountAsync(e => e.OrderId == p.Order.Id && e.NotificationType == EmailNotificationType.OrderConfirmed)));
    }

    [Fact]
    public async Task QueueingTheSameNotificationTwice_StoresOnlyOneEmail()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Dedupe Cake");

        using var scope = _factory.Services.CreateScope();
        var orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        var notifications = scope.ServiceProvider.GetRequiredService<IEmailNotificationService>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var order = (await orders.GetByIdAsync(p.Order.Id, track: false, CancellationToken.None))!;
        var change = new OrderStatusChange(OrderStatus.Pending, OrderStatus.Confirmed, DateTime.UtcNow, null);

        await notifications.QueueOrderStatusChangedAsync(order, change, CancellationToken.None);
        await notifications.QueueOrderStatusChangedAsync(order, change, CancellationToken.None);
        await uow.SaveChangesAsync(CancellationToken.None);

        var db = scope.ServiceProvider.GetRequiredService<Bakery.Infrastructure.Persistence.AppDbContext>();
        Assert.Equal(1, await db.EmailNotifications.CountAsync(e => e.OrderId == p.Order.Id && e.NotificationType == EmailNotificationType.OrderConfirmed));
    }

    [Fact]
    public async Task SmtpPassword_NeverEndsUpInTheEmailLog()
    {
        const string secret = "Sup3r-S3cret-Smtp-Pass";
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Secret Cake");

        using var other = _factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["Email:Password"] = secret })));
        _factory.Email.FailureMessage = $"535 authentication failed for password {secret}";
        _factory.Email.ShouldFail = true;
        try
        {
            using var scope = other.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<Bakery.Infrastructure.Email.OutboxDispatcher>().ProcessBatchAsync(CancellationToken.None);
        }
        finally
        {
            _factory.Email.ShouldFail = false;
            _factory.Email.FailureMessage = "SMTP down (simulated)";
        }

        var rows = await _factory.WithDbAsync(db => db.EmailNotifications.Where(e => e.OrderId == p.Order.Id).ToListAsync());
        Assert.NotEmpty(rows);
        Assert.All(rows, r =>
        {
            Assert.Contains("authentication failed", r.ErrorMessage);
            Assert.DoesNotContain(secret, r.ErrorMessage);
        });
    }

    // ---------- 12: security ----------

    [Fact]
    public async Task AdminOrderOperations_AreForbiddenForCustomers_AndRequireSignIn()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Security Cake");
        var anon = _factory.CreateClient();
        var id = p.Order.Id;

        var calls = new List<Func<HttpClient, Task<HttpResponseMessage>>>
        {
            c => c.PutJsonAsync($"/api/admin/orders/{id}", new UpdateOrderRequest(null, null, 1m, null)),
            c => c.PutJsonAsync($"/api/admin/orders/{id}/status", new UpdateOrderStatusRequest(OrderStatus.Confirmed, null)),
            c => c.PatchJsonAsync($"/api/admin/orders/{id}/status", new UpdateOrderStatusRequest(OrderStatus.Confirmed, null)),
            c => c.PutJsonAsync($"/api/admin/orders/{id}/requests/1", new DecideOrderRequestRequest(OrderRequestStatus.Approved, null)),
            c => c.GetAsync($"/api/admin/orders/{id}/history"),
            c => c.GetAsync($"/api/admin/orders/{id}/requests"),
            c => c.GetAsync("/api/admin/email-notifications")
        };

        foreach (var call in calls)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await call(p.Customer)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await call(anon)).StatusCode);
        }

        Assert.Equal(OrderStatus.Pending, (await (await admin.GetAsync($"/api/admin/orders/{id}")).ReadAsync<OrderDto>())!.OrderStatus);

        // Admins are not customers: they cannot raise customer requests.
        Assert.Equal(HttpStatusCode.Forbidden,
            (await admin.PostJsonAsync($"/api/orders/{id}/cancellation-request", new SubmitOrderRequestRequest("x", null))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anon.PostJsonAsync($"/api/orders/{id}/cancellation-request", new SubmitOrderRequestRequest("x", null))).StatusCode);
    }

    [Fact]
    public async Task MyOrders_ListsOnlyTheSignedInCustomersOrders()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var mine = await PlaceOrderAsync(admin, "My Orders Cake");
        var theirs = await PlaceOrderAsync(admin, "Their Orders Cake");

        var list = (await (await mine.Customer.GetAsync("/api/orders/my-orders")).ReadAsync<Bakery.Application.Common.PagedResult<OrderSummaryDto>>())!;
        Assert.Contains(list.Items, o => o.Id == mine.Order.Id);
        Assert.DoesNotContain(list.Items, o => o.Id == theirs.Order.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await mine.Customer.GetAsync($"/api/orders/{theirs.Order.Id}")).StatusCode);
    }

    [Fact]
    public async Task EmailLog_IsAdminOnly_AndNeverExposesMessageBodies()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var p = await PlaceOrderAsync(admin, "Email Log Cake");
        await DrainAsync();

        var response = await admin.GetAsync($"/api/admin/email-notifications?orderId={p.Order.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<html", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Wheat flour", raw);

        var page = (await response.ReadAsync<Bakery.Application.Common.PagedResult<EmailNotificationDto>>())!;
        Assert.Equal(2, page.TotalCount);
        Assert.All(page.Items, e => Assert.Equal(EmailStatus.Sent, e.Status));

        var failedOnly = (await (await admin.GetAsync("/api/admin/email-notifications?status=Failed")).ReadAsync<Bakery.Application.Common.PagedResult<EmailNotificationDto>>())!;
        Assert.All(failedOnly.Items, e => Assert.Equal(EmailStatus.Failed, e.Status));
    }

    // ---------- 6 (product events) ----------

    [Fact]
    public async Task ProductChanges_EmailOnlyCustomersWhoOptedIn()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var (subscriber, subAuth) = await _factory.RegisterCustomerAsync();
        var (bystander, byAuth) = await _factory.RegisterCustomerAsync();

        // Opt-in is explicit and off by default.
        Assert.False((await (await subscriber.GetAsync("/api/auth/profile")).ReadAsync<ProfileDto>())!.ProductUpdatesOptIn);
        var prefs = await subscriber.PutJsonAsync("/api/auth/profile/preferences", new UpdatePreferencesRequest(true));
        Assert.True((await prefs.ReadAsync<ProfileDto>())!.ProductUpdatesOptIn);
        await DrainAsync();

        var product = await TestData.CreateProductAsync(admin, "Opt In Brownies", price: 120m, quantity: 10);
        await admin.PutJsonAsync($"/api/products/{product.Id}", new SaveProductRequest(
            product.Name, product.Description, product.CategoryId, 150m, 10, product.Unit, true, true, null));
        await admin.PatchJsonAsync($"/api/products/{product.Id}/stock", new UpdateStockRequest(null, null, false));
        await admin.PatchJsonAsync($"/api/products/{product.Id}/stock", new UpdateStockRequest(25, null, null));   // stock edits are off by default
        await DrainAsync();

        var mine = _factory.Email.Sent.Where(m => m.To == subAuth.User.Email && m.Subject.Contains("Opt In Brownies")).ToList();
        Assert.Contains(mine, m => m.Subject == "New at Homemade Bakery: Opt In Brownies");
        var price = Assert.Single(mine, m => m.Subject == "Price update: Opt In Brownies");
        Assert.Contains("150.00", price.Body);
        Assert.Contains("was ₹120.00", price.Body);
        Assert.Contains(mine, m => m.Subject == "Opt In Brownies is currently unavailable");
        Assert.DoesNotContain(mine, m => m.Subject.StartsWith("Stock update"));
        Assert.Contains("opted in to product updates", price.Body);

        Assert.DoesNotContain(_factory.Email.Sent, m => m.To == byAuth.User.Email && m.Subject.Contains("Opt In Brownies"));
        Assert.DoesNotContain(_factory.Email.Sent, m => m.To == BakeryApiFactory.AdminEmail && m.Subject.Contains("Opt In Brownies"));

        // Opting out stops further emails.
        await subscriber.PutJsonAsync("/api/auth/profile/preferences", new UpdatePreferencesRequest(false));
        await admin.PutJsonAsync($"/api/products/{product.Id}", new SaveProductRequest(
            product.Name, product.Description, product.CategoryId, 170m, 25, product.Unit, false, true, null));
        await DrainAsync();
        Assert.Equal(mine.Count, _factory.Email.Sent.Count(m => m.To == subAuth.User.Email && m.Subject.Contains("Opt In Brownies")));
    }

    [Fact]
    public async Task Registration_CanOptInToProductUpdates_ButDefaultsToOff()
    {
        var client = _factory.CreateClient();
        var optedIn = await client.PostJsonAsync("/api/auth/register",
            new RegisterRequest("Opt In Person", "optin-person@example.com", "9811111111", "Passw0rd!x", "Passw0rd!x", true));
        Assert.True((await optedIn.ReadAsync<AuthResponse>())!.User.ProductUpdatesOptIn);

        var plain = await client.PostJsonAsync("/api/auth/register",
            new RegisterRequest("Plain Person", "plain-person@example.com", "9822222222", "Passw0rd!x", "Passw0rd!x"));
        Assert.False((await plain.ReadAsync<AuthResponse>())!.User.ProductUpdatesOptIn);
    }
}
