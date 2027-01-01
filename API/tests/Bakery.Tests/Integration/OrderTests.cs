using System.Net;
using System.Text.RegularExpressions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Domain.Enums;
using Bakery.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Tests.Integration;

public class OrderTests : IClassFixture<BakeryApiFactory>
{
    private readonly BakeryApiFactory _factory;

    public OrderTests(BakeryApiFactory factory) => _factory = factory;

    private static SaveAddressRequest Address(string line = "12 Park Street") =>
        new(line, "Flat 4B", "Kolkata", "West Bengal", "700016", "Near Metro", AddressType.Home, true);

    private async Task<AddressDto> AddAddressAsync(HttpClient customer, string line = "12 Park Street")
    {
        var response = await customer.PostJsonAsync("/api/addresses", Address(line));
        response.EnsureSuccessStatusCode();
        return (await response.ReadAsync<AddressDto>())!;
    }

    private async Task<OrderDto> PlaceOrderAsync(HttpClient customer, int addressId)
    {
        var response = await customer.PostJsonAsync("/api/orders", new PlaceOrderRequest(addressId));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadAsync<OrderDto>())!;
    }

    private async Task<int> StockOfAsync(int productId) =>
        await _factory.WithDbAsync(db => db.Products.Where(p => p.Id == productId).Select(p => p.AvailableQuantity).SingleAsync());

    [Fact]
    public async Task PlaceOrder_CreatesOrderWithSnapshots_ReducesStock_ClearsCart()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Snapshot Cake", price: 150m, quantity: 10,
            ingredients: new List<string> { "Wheat flour", "Butter", "Cashew" });
        var sugar = await TestData.AddGroupAsync(admin, product.Id, "Sugar level", true, "Regular Sugar", "Less Sugar");
        var (customer, auth) = await _factory.RegisterCustomerAsync();
        var address = await AddAddressAsync(customer);

        await customer.PostJsonAsync("/api/cart/items",
            new AddCartItemRequest(product.Id, 2, new List<int> { sugar.Options[1].Id }, "Write 'Happy Birthday'"));

        var order = await PlaceOrderAsync(customer, address.Id);

        Assert.Matches(@"^HMB-\d{8}-[A-Z2-9]{6}$", order.OrderNumber);
        Assert.Equal(OrderStatus.Pending, order.OrderStatus);
        Assert.Equal(PaymentMethod.CashOnDelivery, order.PaymentMethod);
        Assert.Equal(PaymentStatus.Pending, order.PaymentStatus);
        Assert.Equal(300m, order.SubTotal);
        Assert.Equal(40m, order.DeliveryCharge);
        Assert.Equal(340m, order.TotalAmount);
        Assert.Equal(auth.User.FullName, order.Customer.Name);
        Assert.Equal(auth.User.MobileNumber, order.Customer.MobileNumber);
        Assert.Equal("12 Park Street", order.DeliveryAddress!.AddressLine1);
        Assert.Equal("700016", order.DeliveryAddress.Pincode);

        var item = Assert.Single(order.Items);
        Assert.Equal("Snapshot Cake", item.ProductName);
        Assert.Equal(150m, item.UnitPrice);
        Assert.Equal(2, item.Quantity);
        Assert.Equal(300m, item.LineTotal);
        Assert.Equal("Wheat flour, Butter, Cashew", item.Ingredients);
        Assert.Equal("Less Sugar", Assert.Single(item.Customisations).Option);
        Assert.Equal("Write 'Happy Birthday'", item.SpecialInstructions);

        Assert.Equal(8, await StockOfAsync(product.Id));
        var cart = await (await customer.GetAsync("/api/cart")).ReadAsync<CartDto>();
        Assert.Empty(cart!.Items);
    }

    [Fact]
    public async Task OrderHistory_IsPreserved_WhenProductIsLaterChanged()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Original Name", price: 100m, quantity: 10,
            ingredients: new List<string> { "Oats", "Jaggery" });
        var group = await TestData.AddGroupAsync(admin, product.Id, "Sugar", false, "Regular Sugar");
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, new List<int> { group.Options[0].Id }, null));
        var placed = await PlaceOrderAsync(customer, address.Id);

        // Admin rewrites the product and the customer's address later changes.
        await admin.PutJsonAsync($"/api/products/{product.Id}",
            new SaveProductRequest("Renamed", "d", 1, 999m, 5, "box", true, true, new List<string> { "Sugar syrup" }));
        await admin.DeleteAsync($"/api/products/{product.Id}/customisation-groups/{group.Id}");
        await customer.PutJsonAsync($"/api/addresses/{address.Id}", Address("Totally Different Road"));

        var order = await (await customer.GetAsync($"/api/orders/{placed.Id}")).ReadAsync<OrderDto>();
        var item = Assert.Single(order!.Items);
        Assert.Equal("Original Name", item.ProductName);
        Assert.Equal(100m, item.UnitPrice);
        Assert.Equal("Oats, Jaggery", item.Ingredients);
        Assert.Equal("Regular Sugar", Assert.Single(item.Customisations).Option);
        Assert.Equal("12 Park Street", order.DeliveryAddress!.AddressLine1);

        // Even after the product is deleted the order remains readable.
        await admin.DeleteAsync($"/api/products/{product.Id}");
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync($"/api/orders/{placed.Id}")).StatusCode);
    }

    [Fact]
    public async Task PlaceOrder_Validations()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Validation Item", quantity: 10);
        var (alice, _) = await _factory.RegisterCustomerAsync();
        var (bob, _) = await _factory.RegisterCustomerAsync();
        var aliceAddress = await AddAddressAsync(alice);
        var bobAddress = await AddAddressAsync(bob);

        // Empty cart.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await alice.PostJsonAsync("/api/orders", new PlaceOrderRequest(aliceAddress.Id))).StatusCode);

        await alice.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null));

        // Someone else's / missing address.
        Assert.Equal(HttpStatusCode.NotFound, (await alice.PostJsonAsync("/api/orders", new PlaceOrderRequest(bobAddress.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.PostJsonAsync("/api/orders", new PlaceOrderRequest(424242))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await alice.PostJsonAsync("/api/orders", new PlaceOrderRequest(0))).StatusCode);

        // Nothing was consumed by the failures.
        Assert.Equal(10, await StockOfAsync(product.Id));
        var cart = await (await alice.GetAsync("/api/cart")).ReadAsync<CartDto>();
        Assert.Single(cart!.Items);
    }

    [Fact]
    public async Task PlaceOrder_WhenStockDroppedAfterAddingToCart_FailsAtomically()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var plenty = await TestData.CreateProductAsync(admin, "Plenty", quantity: 10);
        var scarce = await TestData.CreateProductAsync(admin, "Became Scarce", quantity: 10);
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(plenty.Id, 2, null, null));
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(scarce.Id, 5, null, null));

        await admin.PatchJsonAsync($"/api/products/{scarce.Id}/stock", new UpdateStockRequest(3, null, null));
        var outboxBefore = await _factory.WithDbAsync(db => db.EmailNotifications.CountAsync());

        var response = await customer.PostJsonAsync("/api/orders", new PlaceOrderRequest(address.Id));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        // The product processed before the failing one must be rolled back too.
        Assert.Equal(10, await StockOfAsync(plenty.Id));
        Assert.Equal(3, await StockOfAsync(scarce.Id));
        Assert.Equal(2, (await (await customer.GetAsync("/api/cart")).ReadAsync<CartDto>())!.Items.Count);
        Assert.Empty((await (await customer.GetAsync("/api/orders")).ReadAsync<PagedResult<OrderSummaryDto>>())!.Items);
        Assert.Equal(outboxBefore, await _factory.WithDbAsync(db => db.EmailNotifications.CountAsync()));
    }

    [Fact]
    public async Task LastUnit_CanOnlyBeBoughtOnce_AndStockNeverGoesNegative()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Last One", quantity: 1);
        var (alice, _) = await _factory.RegisterCustomerAsync();
        var (bob, _) = await _factory.RegisterCustomerAsync();
        var aliceAddress = await AddAddressAsync(alice);
        var bobAddress = await AddAddressAsync(bob);

        // Both customers hold the last unit in their carts (carts do not reserve stock).
        Assert.Equal(HttpStatusCode.OK, (await alice.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await bob.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null))).StatusCode);

        await PlaceOrderAsync(alice, aliceAddress.Id);
        var second = await bob.PostJsonAsync("/api/orders", new PlaceOrderRequest(bobAddress.Id));

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(0, await StockOfAsync(product.Id));
    }

    [Fact]
    public async Task OrderHistory_IsPrivateToEachCustomer_AndAdminSeesEverything()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "History Item", quantity: 20);
        var (alice, _) = await _factory.RegisterCustomerAsync();
        var (bob, _) = await _factory.RegisterCustomerAsync();
        var aliceAddress = await AddAddressAsync(alice);
        var bobAddress = await AddAddressAsync(bob);

        await alice.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null));
        var aliceOrder = await PlaceOrderAsync(alice, aliceAddress.Id);
        await bob.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 2, null, null));
        var bobOrder = await PlaceOrderAsync(bob, bobAddress.Id);

        var aliceList = await (await alice.GetAsync("/api/orders")).ReadAsync<PagedResult<OrderSummaryDto>>();
        Assert.Equal(aliceOrder.Id, Assert.Single(aliceList!.Items).Id);

        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync($"/api/orders/{bobOrder.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await alice.GetAsync($"/api/orders/{aliceOrder.Id}")).StatusCode);

        var adminList = await (await admin.GetAsync("/api/admin/orders?pageSize=100")).ReadAsync<PagedResult<OrderSummaryDto>>();
        Assert.Contains(adminList!.Items, o => o.Id == aliceOrder.Id);
        Assert.Contains(adminList.Items, o => o.Id == bobOrder.Id);
        var detail = await (await admin.GetAsync($"/api/admin/orders/{bobOrder.Id}")).ReadAsync<OrderDto>();
        Assert.Equal(bobOrder.OrderNumber, detail!.OrderNumber);
        Assert.Equal(2, detail.Items.Single().Quantity);
        Assert.NotEmpty(detail.AllowedNextStatuses);

        var bySearch = await (await admin.GetAsync($"/api/admin/orders?search={aliceOrder.OrderNumber}")).ReadAsync<PagedResult<OrderSummaryDto>>();
        Assert.Equal(aliceOrder.Id, Assert.Single(bySearch!.Items).Id);
    }

    [Fact]
    public async Task AdminEndpoints_AreForbiddenForCustomers_AndAnonymous()
    {
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var anon = _factory.CreateClient();

        foreach (var url in new[] { "/api/admin/orders", "/api/admin/orders/1", "/api/admin/dashboard" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync(url)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden,
            (await customer.PatchJsonAsync("/api/admin/orders/1/status", new UpdateOrderStatusRequest(OrderStatus.Confirmed))).StatusCode);

        var admin = await _factory.CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostJsonAsync("/api/orders", new PlaceOrderRequest(1))).StatusCode);
    }

    [Fact]
    public async Task Admin_CanWalkAnOrderThroughItsLifecycle()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Lifecycle Item", quantity: 10);
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null));
        var order = await PlaceOrderAsync(customer, address.Id);

        foreach (var status in new[] { OrderStatus.Confirmed, OrderStatus.Preparing, OrderStatus.Ready, OrderStatus.OutForDelivery, OrderStatus.Delivered })
        {
            var response = await admin.PatchJsonAsync($"/api/admin/orders/{order.Id}/status", new UpdateOrderStatusRequest(status));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(status, (await response.ReadAsync<OrderDto>())!.OrderStatus);
        }

        var final = await (await customer.GetAsync($"/api/orders/{order.Id}")).ReadAsync<OrderDto>();
        Assert.Equal(OrderStatus.Delivered, final!.OrderStatus);
        Assert.Equal(PaymentStatus.Paid, final.PaymentStatus);
        Assert.Empty(final.AllowedNextStatuses);

        // Terminal state cannot change.
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await admin.PatchJsonAsync($"/api/admin/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatus.Cancelled))).StatusCode);
        Assert.Equal(9, await StockOfAsync(product.Id));
    }

    [Fact]
    public async Task InvalidStatusTransitions_AreRejected()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Transition Item", quantity: 10);
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null));
        var order = await PlaceOrderAsync(customer, address.Id);

        // Skipping steps and moving backwards are both invalid.
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await admin.PatchJsonAsync($"/api/admin/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatus.Delivered))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await admin.PatchJsonAsync($"/api/admin/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatus.Pending))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PatchJsonAsync($"/api/admin/orders/{order.Id}/status", new UpdateOrderStatusRequest((OrderStatus)99))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.PatchJsonAsync("/api/admin/orders/999999/status", new UpdateOrderStatusRequest(OrderStatus.Confirmed))).StatusCode);

        var unchanged = await (await admin.GetAsync($"/api/admin/orders/{order.Id}")).ReadAsync<OrderDto>();
        Assert.Equal(OrderStatus.Pending, unchanged!.OrderStatus);
    }

    [Fact]
    public async Task CancellingAnOrder_ReturnsStock_ExactlyOnce()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Cancel Item", quantity: 10);
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 4, null, null));
        var order = await PlaceOrderAsync(customer, address.Id);
        Assert.Equal(6, await StockOfAsync(product.Id));

        var cancel = await admin.PatchJsonAsync($"/api/admin/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatus.Cancelled));
        var cancelled = await cancel.ReadAsync<OrderDto>();
        Assert.Equal(OrderStatus.Cancelled, cancelled!.OrderStatus);
        Assert.Equal(PaymentStatus.Cancelled, cancelled.PaymentStatus);
        Assert.Equal(10, await StockOfAsync(product.Id));

        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await admin.PatchJsonAsync($"/api/admin/orders/{order.Id}/status", new UpdateOrderStatusRequest(OrderStatus.Cancelled))).StatusCode);
        Assert.Equal(10, await StockOfAsync(product.Id));
    }

    [Fact]
    public async Task AdminOrderList_FiltersByStatus()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Filter Item", quantity: 20);
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null));
        var pending = await PlaceOrderAsync(customer, address.Id);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null));
        var confirmed = await PlaceOrderAsync(customer, address.Id);
        await admin.PatchJsonAsync($"/api/admin/orders/{confirmed.Id}/status", new UpdateOrderStatusRequest(OrderStatus.Confirmed));

        var list = await (await admin.GetAsync("/api/admin/orders?status=Confirmed&pageSize=100")).ReadAsync<PagedResult<OrderSummaryDto>>();
        Assert.All(list!.Items, o => Assert.Equal(OrderStatus.Confirmed, o.OrderStatus));
        Assert.Contains(list.Items, o => o.Id == confirmed.Id);
        Assert.DoesNotContain(list.Items, o => o.Id == pending.Id);
    }

    [Fact]
    public async Task Dashboard_ReportsProductAndOrderCounts()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var before = await (await admin.GetAsync("/api/admin/dashboard")).ReadAsync<DashboardDto>();

        var available = await TestData.CreateProductAsync(admin, "Dash Available", quantity: 5);
        await TestData.CreateProductAsync(admin, "Dash Sold Out", quantity: 0);
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(available.Id, 1, null, null));
        var order = await PlaceOrderAsync(customer, address.Id);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(available.Id, 1, null, null));
        var second = await PlaceOrderAsync(customer, address.Id);
        await admin.PatchJsonAsync($"/api/admin/orders/{second.Id}/status", new UpdateOrderStatusRequest(OrderStatus.Confirmed));

        var after = (await (await admin.GetAsync("/api/admin/dashboard")).ReadAsync<DashboardDto>())!;
        Assert.Equal(before!.TotalProducts + 2, after.TotalProducts);
        Assert.Equal(before.AvailableProducts + 1, after.AvailableProducts);
        Assert.Equal(before.OutOfStockProducts + 1, after.OutOfStockProducts);
        Assert.Equal(before.TotalOrders + 2, after.TotalOrders);
        Assert.Equal(before.PendingOrders + 1, after.PendingOrders);
        Assert.Equal(before.ConfirmedOrders + 1, after.ConfirmedOrders);
        Assert.Equal(before.DeliveredOrders, after.DeliveredOrders);
        Assert.Equal(second.Id, after.RecentOrders[0].Id);
        Assert.Contains(after.RecentOrders, o => o.Id == order.Id);
    }

    // ---------- Email workflow ----------

    [Fact]
    public async Task PlacingAnOrder_QueuesOneEmailForAdminAndOneForCustomer_WithFullDetails()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Email Cookie", price: 80m, quantity: 10,
            ingredients: new List<string> { "Wheat flour", "Butter", "Cashew" });
        var group = await TestData.AddGroupAsync(admin, product.Id, "Sugar level", false, "Regular Sugar", "Less Sugar");
        var (customer, auth) = await _factory.RegisterCustomerAsync();
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items",
            new AddCartItemRequest(product.Id, 3, new List<int> { group.Options[1].Id }, "No <b>nuts</b> please"));
        var order = await PlaceOrderAsync(customer, address.Id);

        // The order is saved and emails are queued, but nothing has been sent yet.
        Assert.DoesNotContain(_factory.Email.Sent, m => m.Subject.Contains(order.OrderNumber));
        var queued = await _factory.WithDbAsync(db => db.EmailNotifications.Where(m => m.DeduplicationKey.Contains(order.OrderNumber)).ToListAsync());
        Assert.Equal(2, queued.Count);

        await _factory.DispatchOutboxAsync();

        var mails = _factory.Email.Sent.Where(m => m.Subject.Contains(order.OrderNumber)).ToList();
        Assert.Equal(2, mails.Count);
        var toAdmin = Assert.Single(mails, m => m.To == BakeryApiFactory.AdminEmail);
        Assert.Equal($"New Bakery Order Received - {order.OrderNumber}", toAdmin.Subject);
        Assert.Contains(auth.User.Email, toAdmin.Body);
        Assert.Contains(auth.User.MobileNumber, toAdmin.Body);
        Assert.Contains("Order date and time:", toAdmin.Body);
        Assert.Contains("Subtotal", toAdmin.Body);
        Assert.Contains("Delivery charges", toAdmin.Body);
        var toCustomer = Assert.Single(mails, m => m.To == auth.User.Email);

        foreach (var mail in new[] { toAdmin, toCustomer })
        {
            Assert.Contains(order.OrderNumber, mail.Body);
            Assert.Contains(auth.User.FullName, mail.Body);
            Assert.Contains("Email Cookie", mail.Body);
            Assert.Contains("Wheat flour, Butter, Cashew", mail.Body);
            Assert.Contains("Sugar level: Less Sugar", mail.Body);
            Assert.Contains("12 Park Street", mail.Body);
            Assert.Contains("Kolkata", mail.Body);
            Assert.Contains("240.00", mail.Body);   // line total 3 x 80
            Assert.Contains("280.00", mail.Body);   // total incl. delivery
            Assert.Contains(">3</td>", mail.Body);
            // User text is HTML-encoded, never injected as markup.
            Assert.Contains("No &lt;b&gt;nuts&lt;/b&gt; please", mail.Body);
            Assert.DoesNotContain("<b>nuts</b>", mail.Body);
        }
    }

    [Fact]
    public async Task EmailFailure_DoesNotLoseTheOrder_AndIsRetriedWithoutDuplicates()
    {
        await _factory.DispatchOutboxAsync();   // start from an empty queue so counts below are exact
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Retry Item", quantity: 10);
        var (customer, auth) = await _factory.RegisterCustomerAsync();
        await _factory.DispatchOutboxAsync();   // drain the registration notification before testing order sends
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null));

        _factory.Email.ShouldFail = true;
        OrderDto order;
        try
        {
            order = await PlaceOrderAsync(customer, address.Id);
            await _factory.DispatchOutboxAsync();   // SMTP is down: both sends fail
        }
        finally
        {
            _factory.Email.ShouldFail = false;
        }

        // Order exists regardless of the email outage.
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync($"/api/orders/{order.Id}")).StatusCode);
        var failed = await _factory.WithDbAsync(db => db.EmailNotifications.Where(m => m.DeduplicationKey.Contains(order.OrderNumber)).ToListAsync());
        Assert.All(failed, m =>
        {
            Assert.Equal(EmailStatus.Pending, m.Status);
            Assert.Equal(1, m.AttemptCount);
            Assert.Contains("SMTP down", m.ErrorMessage);
            Assert.True(m.NextAttemptAt > DateTime.UtcNow.AddSeconds(-1)); // backoff scheduled
        });
        Assert.DoesNotContain(_factory.Email.Sent, m => m.Subject.Contains(order.OrderNumber));

        // Not due yet: a dispatch right away does nothing.
        Assert.Equal(0, await _factory.DispatchOutboxAsync());

        await Task.Delay(1500);
        Assert.Equal(2, await _factory.DispatchOutboxAsync());
        Assert.Equal(2, _factory.Email.Sent.Count(m => m.Subject.Contains(order.OrderNumber)));

        // Already delivered messages are never sent again.
        Assert.Equal(0, await _factory.DispatchOutboxAsync());
        Assert.Equal(2, _factory.Email.Sent.Count(m => m.Subject.Contains(order.OrderNumber)));
        Assert.Contains(_factory.Email.Sent, m => m.To == auth.User.Email && m.Subject.Contains(order.OrderNumber));
    }

    [Fact]
    public async Task EmailThatKeepsFailing_IsEventuallyMarkedFailed_AndStopsRetrying()
    {
        await _factory.DispatchOutboxAsync();
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Doomed Email", quantity: 10);
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null));
        var order = await PlaceOrderAsync(customer, address.Id);

        _factory.Email.ShouldFail = true;
        try
        {
            for (var attempt = 0; attempt < 6; attempt++)
            {
                // Pretend the backoff delay has elapsed.
                await _factory.WithDbAsync(async db =>
                    await db.EmailNotifications.Where(m => m.DeduplicationKey.Contains(order.OrderNumber))
                        .ExecuteUpdateAsync(s => s.SetProperty(m => m.NextAttemptAt, DateTime.UtcNow.AddSeconds(-1))) );
                await _factory.DispatchOutboxAsync();
            }
        }
        finally
        {
            _factory.Email.ShouldFail = false;
        }

        var messages = await _factory.WithDbAsync(db => db.EmailNotifications.Where(m => m.DeduplicationKey.Contains(order.OrderNumber)).ToListAsync());
        Assert.All(messages, m =>
        {
            Assert.Equal(EmailStatus.Failed, m.Status);
            Assert.Equal(6, m.AttemptCount);
        });
        Assert.Equal(0, await _factory.DispatchOutboxAsync());
        Assert.Equal(HttpStatusCode.OK, (await customer.GetAsync($"/api/orders/{order.Id}")).StatusCode);
    }

    [Fact]
    public async Task Outbox_SkipsMessagesLockedByAnotherWorker()
    {
        await _factory.DispatchOutboxAsync();
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Lock Item", quantity: 10);
        var (customer, _) = await _factory.RegisterCustomerAsync();
        await _factory.DispatchOutboxAsync();   // leave only the order notifications for the lock assertion
        var address = await AddAddressAsync(customer);
        await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null));
        var order = await PlaceOrderAsync(customer, address.Id);

        // Simulate another worker having claimed the messages a moment ago.
        await _factory.WithDbAsync(async db =>
            await db.EmailNotifications.Where(m => m.DeduplicationKey.Contains(order.OrderNumber))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.LockedUntil, (DateTime?)DateTime.UtcNow.AddMinutes(5))));

        Assert.Equal(0, await _factory.DispatchOutboxAsync());
        Assert.DoesNotContain(_factory.Email.Sent, m => m.Subject.Contains(order.OrderNumber));
    }
}
