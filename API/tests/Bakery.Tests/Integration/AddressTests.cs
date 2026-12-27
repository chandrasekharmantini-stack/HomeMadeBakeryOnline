using System.Net;
using Bakery.Application.Dtos;
using Bakery.Domain.Enums;
using Bakery.Tests.Infrastructure;

namespace Bakery.Tests.Integration;

public class AddressTests : IClassFixture<BakeryApiFactory>
{
    private readonly BakeryApiFactory _factory;

    public AddressTests(BakeryApiFactory factory) => _factory = factory;

    private static SaveAddressRequest Addr(string line1 = "12 Park Street", string pincode = "700016", bool isDefault = false,
        AddressType type = AddressType.Home) =>
        new(line1, "Near Metro", "Kolkata", "West Bengal", pincode, "Opp. Post Office", type, isDefault);

    private static async Task<AddressDto> AddAsync(HttpClient client, SaveAddressRequest request)
    {
        var response = await client.PostJsonAsync("/api/addresses", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadAsync<AddressDto>())!;
    }

    [Fact]
    public async Task FirstAddress_BecomesDefault_AndNewDefaultReplacesIt()
    {
        var (customer, _) = await _factory.RegisterCustomerAsync();

        var first = await AddAsync(customer, Addr("First"));
        Assert.True(first.IsDefault);

        var second = await AddAsync(customer, Addr("Second"));
        Assert.False(second.IsDefault);

        var third = await AddAsync(customer, Addr("Third", isDefault: true));
        Assert.True(third.IsDefault);

        var list = await (await customer.GetAsync("/api/addresses")).ReadAsync<List<AddressDto>>();
        Assert.Equal(3, list!.Count);
        Assert.Equal(third.Id, Assert.Single(list, a => a.IsDefault).Id);
        Assert.Equal(third.Id, list[0].Id); // default listed first
    }

    [Fact]
    public async Task SetDefault_SwitchesDefault()
    {
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var a = await AddAsync(customer, Addr("A"));
        var b = await AddAsync(customer, Addr("B"));

        var response = await customer.PutAsync($"/api/addresses/{b.Id}/default", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var list = await (await customer.GetAsync("/api/addresses")).ReadAsync<List<AddressDto>>();
        Assert.Equal(b.Id, Assert.Single(list!, x => x.IsDefault).Id);

        // Setting the current default again is a no-op, not an error.
        Assert.Equal(HttpStatusCode.OK, (await customer.PutAsync($"/api/addresses/{b.Id}/default", null)).StatusCode);
        list = await (await customer.GetAsync("/api/addresses")).ReadAsync<List<AddressDto>>();
        Assert.Equal(b.Id, Assert.Single(list!, x => x.IsDefault).Id);
        Assert.Contains(list!, x => x.Id == a.Id && !x.IsDefault);
    }

    [Fact]
    public async Task Update_ChangesFields_AndKeepsDefault()
    {
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var a = await AddAsync(customer, Addr("Before"));

        var updated = await (await customer.PutJsonAsync($"/api/addresses/{a.Id}",
            Addr("After", "560001", false, AddressType.Work))).ReadAsync<AddressDto>();

        Assert.Equal("After", updated!.AddressLine1);
        Assert.Equal("560001", updated.Pincode);
        Assert.Equal(AddressType.Work, updated.AddressType);
        Assert.True(updated.IsDefault);
    }

    [Fact]
    public async Task DeletingDefault_PromotesAnotherAddress()
    {
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var a = await AddAsync(customer, Addr("A"));
        var b = await AddAsync(customer, Addr("B"));

        Assert.Equal(HttpStatusCode.NoContent, (await customer.DeleteAsync($"/api/addresses/{a.Id}")).StatusCode);

        var list = await (await customer.GetAsync("/api/addresses")).ReadAsync<List<AddressDto>>();
        var only = Assert.Single(list!);
        Assert.Equal(b.Id, only.Id);
        Assert.True(only.IsDefault);

        Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync($"/api/addresses/{a.Id}")).StatusCode);
    }

    [Fact]
    public async Task Customers_CanOnlyAccessTheirOwnAddresses()
    {
        var (alice, _) = await _factory.RegisterCustomerAsync();
        var (bob, _) = await _factory.RegisterCustomerAsync();
        var aliceAddress = await AddAsync(alice, Addr("Alice home"));

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/addresses/{aliceAddress.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PutJsonAsync($"/api/addresses/{aliceAddress.Id}", Addr("Hijack"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/api/addresses/{aliceAddress.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PutAsync($"/api/addresses/{aliceAddress.Id}/default", null)).StatusCode);

        Assert.Empty((await (await bob.GetAsync("/api/addresses")).ReadAsync<List<AddressDto>>())!);

        // Alice's address is untouched.
        var still = await (await alice.GetAsync($"/api/addresses/{aliceAddress.Id}")).ReadAsync<AddressDto>();
        Assert.Equal("Alice home", still!.AddressLine1);
        Assert.True(still.IsDefault);
    }

    [Fact]
    public async Task Addresses_RequireCustomerRole()
    {
        var admin = await _factory.CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/addresses")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/addresses")).StatusCode);
    }

    [Theory]
    [InlineData("", "700016")]
    [InlineData("12 Park Street", "70001")]
    [InlineData("12 Park Street", "ABC123")]
    [InlineData("12 Park Street", "000000")]
    public async Task InvalidAddress_Returns400(string line1, string pincode)
    {
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var response = await customer.PostJsonAsync("/api/addresses", Addr(line1, pincode));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AddressCount_IsCapped()
    {
        var (customer, _) = await _factory.RegisterCustomerAsync();
        for (var i = 0; i < 10; i++) await AddAsync(customer, Addr($"Addr {i}"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await customer.PostJsonAsync("/api/addresses", Addr("One too many"))).StatusCode);
    }
}
