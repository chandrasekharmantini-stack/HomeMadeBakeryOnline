using System.Net;
using System.Text;
using Bakery.Application.Dtos;
using Bakery.Tests.Infrastructure;

namespace Bakery.Tests.Integration;

public class CartTests : IClassFixture<BakeryApiFactory>
{
    private readonly BakeryApiFactory _factory;

    public CartTests(BakeryApiFactory factory) => _factory = factory;

    private static AddCartItemRequest Add(int productId, int qty = 1, List<int>? options = null, string? note = null) =>
        new(productId, qty, options, note);

    [Fact]
    public async Task Cart_CalculatesSubtotalDeliveryAndTotal_OnTheServer()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Priced Cookie", price: 120m, quantity: 50);
        var (customer, _) = await _factory.RegisterCustomerAsync();

        var small = await (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 2))).ReadAsync<CartDto>();
        Assert.Equal(240m, small!.SubTotal);
        Assert.Equal(40m, small.DeliveryCharge);
        Assert.Equal(280m, small.TotalAmount);
        Assert.Equal(2, small.ItemCount);

        // 5 x 120 = 600 >= free-delivery threshold (500)
        var big = await (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 3))).ReadAsync<CartDto>();
        Assert.Single(big!.Items);
        Assert.Equal(5, big.Items[0].Quantity);
        Assert.Equal(600m, big.SubTotal);
        Assert.Equal(0m, big.DeliveryCharge);
        Assert.Equal(600m, big.TotalAmount);
    }

    [Fact]
    public async Task EmptyCart_HasZeroTotals()
    {
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var cart = await (await customer.GetAsync("/api/cart")).ReadAsync<CartDto>();

        Assert.Empty(cart!.Items);
        Assert.Equal(0m, cart.TotalAmount);
        Assert.Equal(0m, cart.DeliveryCharge);
    }

    [Fact]
    public async Task Client_CannotInjectPrices()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Honest Price", price: 200m, quantity: 10);
        var (customer, _) = await _factory.RegisterCustomerAsync();

        var payload = $"{{\"productId\":{product.Id},\"quantity\":1,\"unitPrice\":1,\"price\":1,\"lineTotal\":1,\"subTotal\":1,\"totalAmount\":1}}";
        var response = await customer.PostAsync("/api/cart/items", new StringContent(payload, Encoding.UTF8, "application/json"));
        var cart = await response.ReadAsync<CartDto>();

        Assert.Equal(200m, cart!.Items.Single().UnitPrice);
        Assert.Equal(200m, cart.SubTotal);
    }

    [Fact]
    public async Task Cart_ReflectsCurrentPrice_WhenAdminChangesIt()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Moving Price", price: 100m, quantity: 10);
        var (customer, _) = await _factory.RegisterCustomerAsync();
        await customer.PostJsonAsync("/api/cart/items", Add(product.Id));

        await admin.PutJsonAsync($"/api/products/{product.Id}",
            new SaveProductRequest("Moving Price", "d", 1, 150m, 10, "box", true, true, null));

        var cart = await (await customer.GetAsync("/api/cart")).ReadAsync<CartDto>();
        Assert.Equal(150m, cart!.Items.Single().UnitPrice);
    }

    [Fact]
    public async Task UpdateAndRemoveAndClear_Work()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var a = await TestData.CreateProductAsync(admin, "Cart A", price: 50m, quantity: 20);
        var b = await TestData.CreateProductAsync(admin, "Cart B", price: 60m, quantity: 20);
        var (customer, _) = await _factory.RegisterCustomerAsync();

        await customer.PostJsonAsync("/api/cart/items", Add(a.Id));
        var cart = await (await customer.PostJsonAsync("/api/cart/items", Add(b.Id))).ReadAsync<CartDto>();
        var itemA = cart!.Items.Single(i => i.ProductId == a.Id);

        var updated = await (await customer.PutJsonAsync($"/api/cart/items/{itemA.Id}", new UpdateCartItemRequest(4))).ReadAsync<CartDto>();
        Assert.Equal(4, updated!.Items.Single(i => i.ProductId == a.Id).Quantity);
        Assert.Equal(200m + 60m, updated.SubTotal);

        var removed = await (await customer.DeleteAsync($"/api/cart/items/{itemA.Id}")).ReadAsync<CartDto>();
        Assert.Single(removed!.Items);

        var cleared = await (await customer.DeleteAsync("/api/cart")).ReadAsync<CartDto>();
        Assert.Empty(cleared!.Items);
    }

    [Fact]
    public async Task Quantity_MustBePositive_AndWithinLimits()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Qty Item", quantity: 500);
        var (customer, _) = await _factory.RegisterCustomerAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, -2))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 51))).StatusCode);
    }

    [Fact]
    public async Task Stock_IsEnforcedOnAddAndUpdate()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Scarce", quantity: 3);
        var (customer, _) = await _factory.RegisterCustomerAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 4))).StatusCode);

        var cart = await (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 3))).ReadAsync<CartDto>();
        Assert.Equal(HttpStatusCode.Conflict, (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await customer.PutJsonAsync($"/api/cart/items/{cart!.Items.Single().Id}", new UpdateCartItemRequest(4))).StatusCode);
    }

    [Fact]
    public async Task UnavailableOrMissingProducts_CannotBeAdded()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var off = await TestData.CreateProductAsync(admin, "Switched Off", isAvailable: false);
        var outOfStock = await TestData.CreateProductAsync(admin, "Sold Out", quantity: 0);
        var (customer, _) = await _factory.RegisterCustomerAsync();

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await customer.PostJsonAsync("/api/cart/items", Add(off.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await customer.PostJsonAsync("/api/cart/items", Add(outOfStock.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.PostJsonAsync("/api/cart/items", Add(987654))).StatusCode);
    }

    [Fact]
    public async Task Item_BecomesInvalid_WhenStockDropsAfterAdding()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Dropping Stock", quantity: 10);
        var (customer, _) = await _factory.RegisterCustomerAsync();
        await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 5));

        await admin.PatchJsonAsync($"/api/products/{product.Id}/stock", new UpdateStockRequest(2, null, null));

        var cart = await (await customer.GetAsync("/api/cart")).ReadAsync<CartDto>();
        Assert.True(cart!.HasIssues);
        Assert.False(cart.Items.Single().IsValid);
        Assert.NotEmpty(cart.Items.Single().Issues);
    }

    [Fact]
    public async Task Customisation_IsValidatedOnTheBackend()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var cookie = await TestData.CreateProductAsync(admin, "Custom Cookie", quantity: 20);
        var other = await TestData.CreateProductAsync(admin, "Other Cookie", quantity: 20);
        var sugar = await TestData.AddGroupAsync(admin, cookie.Id, "Sugar", true, "Regular Sugar", "Less Sugar");
        var salt = await TestData.AddGroupAsync(admin, other.Id, "Salt", false, "Regular Salt");
        var (customer, _) = await _factory.RegisterCustomerAsync();

        // Required group missing.
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.PostJsonAsync("/api/cart/items", Add(cookie.Id))).StatusCode);
        // Option belonging to a different product.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await customer.PostJsonAsync("/api/cart/items", Add(cookie.Id, 1, new List<int> { salt.Options[0].Id }))).StatusCode);
        // Two options from one group.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await customer.PostJsonAsync("/api/cart/items", Add(cookie.Id, 1, sugar.Options.Select(o => o.Id).ToList()))).StatusCode);
        // Unknown option id.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await customer.PostJsonAsync("/api/cart/items", Add(cookie.Id, 1, new List<int> { 424242 }))).StatusCode);

        var ok = await (await customer.PostJsonAsync("/api/cart/items",
            Add(cookie.Id, 1, new List<int> { sugar.Options[1].Id }, "Please pack gently"))).ReadAsync<CartDto>();
        var line = ok!.Items.Single();
        Assert.Equal("Sugar", line.Customisations.Single().Group);
        Assert.Equal("Less Sugar", line.Customisations.Single().Option);
        Assert.Equal("Please pack gently", line.SpecialInstructions);
    }

    [Fact]
    public async Task SameProductWithDifferentCustomisation_CreatesSeparateLines_ButStockIsSharedAcrossLines()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Two Lines", quantity: 5);
        var sugar = await TestData.AddGroupAsync(admin, product.Id, "Sugar", false, "Regular", "Less");
        var (customer, _) = await _factory.RegisterCustomerAsync();

        await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 3, new List<int> { sugar.Options[0].Id }));
        var cart = await (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 2, new List<int> { sugar.Options[1].Id }))).ReadAsync<CartDto>();
        Assert.Equal(2, cart!.Items.Count);

        Assert.Equal(HttpStatusCode.Conflict,
            (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 1, new List<int> { sugar.Options[1].Id }))).StatusCode);
    }

    [Fact]
    public async Task SpecialInstructions_AreRejected_WhenProductDoesNotAllowThem()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "No Notes", allowSpecialInstructions: false);
        var (customer, _) = await _factory.RegisterCustomerAsync();

        Assert.Equal(HttpStatusCode.BadRequest,
            (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 1, null, "extra crispy"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await customer.PostJsonAsync("/api/cart/items", Add(product.Id, 1, null, new string('x', 501)))).StatusCode);
    }

    [Fact]
    public async Task Customers_CannotTouchEachOthersCartItems_AndAdminHasNoCart()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Owned Item", quantity: 10);
        var (alice, _) = await _factory.RegisterCustomerAsync();
        var (bob, _) = await _factory.RegisterCustomerAsync();

        var cart = await (await alice.PostJsonAsync("/api/cart/items", Add(product.Id, 2))).ReadAsync<CartDto>();
        var aliceItem = cart!.Items.Single();

        Assert.Equal(HttpStatusCode.NotFound, (await bob.PutJsonAsync($"/api/cart/items/{aliceItem.Id}", new UpdateCartItemRequest(9))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/cart/items/{aliceItem.Id}")).StatusCode);

        var bobCart = await (await bob.GetAsync("/api/cart")).ReadAsync<CartDto>();
        Assert.Empty(bobCart!.Items);
        var aliceAgain = await (await alice.GetAsync("/api/cart")).ReadAsync<CartDto>();
        Assert.Equal(2, aliceAgain!.Items.Single().Quantity);

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/cart")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/cart")).StatusCode);
    }
}
