using System.Net;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Tests.Integration;

public class ProductTests : IClassFixture<BakeryApiFactory>
{
    private readonly BakeryApiFactory _factory;

    public ProductTests(BakeryApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Search_IsParameterised_SoSqlInjectionPayloadsAreHarmless()
    {
        var client = _factory.CreateClient();
        foreach (var payload in new[] { "' OR '1'='1", "'; DROP TABLE Products; --", "%' OR 1=1 --" })
        {
            var response = await client.GetAsync($"/api/products?search={Uri.EscapeDataString(payload)}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Empty((await response.ReadAsync<PagedResult<ProductListItemDto>>())!.Items);
        }

        var admin = await _factory.CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/products")).StatusCode);
    }

    [Fact]
    public async Task SwaggerDocument_IsGenerated_ForAllModules_AndHealthIsUp()
    {
        var client = _factory.CreateClient();
        var json = await client.GetStringAsync("/swagger/v1/swagger.json");

        foreach (var path in new[]
                 {
                     "/api/auth/register", "/api/auth/login", "/api/auth/forgot-password", "/api/auth/reset-password", "/api/auth/profile",
                     "/api/products", "/api/products/{id}/stock", "/api/products/{id}/images", "/api/cart/items", "/api/addresses",
                     "/api/orders", "/api/admin/orders/{id}/status", "/api/admin/dashboard"
                 })
        {
            Assert.Contains($"\"{path}\"", json);
        }

        Assert.Contains("\"bearer\"", json);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    private const string SampleDescription =
        "Enjoy our delicious homemade Half Moon Biscuits, freshly prepared with wheat flour (Godhuma Pindi), sugar, butter, pure ghee and baking powder. " +
        "Topped with crunchy cashews and almonds, these biscuits are baked in a microwave to achieve a delightful texture and rich homemade taste. " +
        "Perfect for tea-time snacks and sharing with family and friends. Made with love and quality ingredients!";

    private static SaveProductRequest Save(string name, string? description, decimal price = 100m, int quantity = 10) =>
        new(name, description, 2, price, quantity, "box", true, true, new List<string> { "Wheat flour" });

    private async Task<ProductDto> CreateWithDescriptionAsync(HttpClient admin, string name, string? description)
    {
        var response = await admin.PostJsonAsync("/api/products", Save(name, description));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadAsync<ProductDto>())!;
    }

    [Fact]
    public async Task Description_IsSavedAndReturnedInFull_ByCreateDetailAndList()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var created = await CreateWithDescriptionAsync(admin, "Described Half Moon", SampleDescription);
        Assert.Equal(SampleDescription, created.Description);

        var detail = await (await _factory.CreateClient().GetAsync($"/api/products/{created.Id}")).ReadAsync<ProductDto>();
        Assert.Equal(SampleDescription, detail!.Description);

        var list = await (await _factory.CreateClient().GetAsync("/api/products?search=Described Half Moon")).ReadAsync<PagedResult<ProductListItemDto>>();
        Assert.Equal(SampleDescription, Assert.Single(list!.Items).Description);

        var stored = await _factory.WithDbAsync(db => db.Products.Where(p => p.Id == created.Id).Select(p => p.Description).SingleAsync());
        Assert.Equal(SampleDescription, stored);
    }

    [Fact]
    public async Task LongDescription_IsStoredWithoutTruncation()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var longText = string.Concat(Enumerable.Range(0, 300).Select(i => $"Sentence number {i} about our lovingly baked biscuits. ")).Trim();
        Assert.InRange(longText.Length, 15_000, 20_000);

        var created = await CreateWithDescriptionAsync(admin, "Very Long Description", longText);
        Assert.Equal(longText.Length, created.Description!.Length);

        var detail = await (await admin.GetAsync($"/api/products/{created.Id}")).ReadAsync<ProductDto>();
        Assert.Equal(longText, detail!.Description);
        var length = await _factory.WithDbAsync(db => db.Products.Where(p => p.Id == created.Id).Select(p => p.Description!.Length).SingleAsync());
        Assert.Equal(longText.Length, length);
    }

    [Fact]
    public async Task Description_OverTheRequestCap_IsRejected_NotTruncated()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var response = await admin.PostJsonAsync("/api/products", Save("Too Wordy", new string('x', 20_001)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("description", (await response.ReadAsync<Microsoft.AspNetCore.Mvc.ValidationProblemDetails>())!.Errors.Keys);
    }

    [Fact]
    public async Task Description_IsTrimmed_AndOptional()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var trimmed = await CreateWithDescriptionAsync(admin, "Trimmed Desc", "  \n Fresh and tasty.  \t");
        Assert.Equal("Fresh and tasty.", trimmed.Description);

        var none = await CreateWithDescriptionAsync(admin, "No Desc", null);
        Assert.Null(none.Description);
        var blank = await CreateWithDescriptionAsync(admin, "Blank Desc", "   ");
        Assert.Null(blank.Description);

        // Name stays mandatory even though the description is optional.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostJsonAsync("/api/products", Save("", SampleDescription))).StatusCode);
    }

    [Fact]
    public async Task UpdatingDescription_Works_AndUnrelatedUpdatesPreserveIt()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await CreateWithDescriptionAsync(admin, "Update Desc", "Original description.");

        var changed = await (await admin.PutJsonAsync($"/api/products/{product.Id}", Save("Update Desc", SampleDescription))).ReadAsync<ProductDto>();
        Assert.Equal(SampleDescription, changed!.Description);

        // Price/stock changes that omit the description must not wipe it.
        var priced = await (await admin.PutJsonAsync($"/api/products/{product.Id}", Save("Update Desc", null, price: 175m, quantity: 3))).ReadAsync<ProductDto>();
        Assert.Equal(175m, priced!.Price);
        Assert.Equal(SampleDescription, priced.Description);

        var stock = await (await admin.PatchJsonAsync($"/api/products/{product.Id}/stock", new UpdateStockRequest(40, null, null))).ReadAsync<ProductDto>();
        Assert.Equal(SampleDescription, stock!.Description);
        var ingredients = await (await admin.PutJsonAsync($"/api/products/{product.Id}/ingredients",
            new ReplaceIngredientsRequest(new List<string> { "Oats" }))).ReadAsync<ProductDto>();
        Assert.Equal(SampleDescription, ingredients!.Description);

        // An explicit empty string clears it.
        var cleared = await (await admin.PutJsonAsync($"/api/products/{product.Id}", Save("Update Desc", ""))).ReadAsync<ProductDto>();
        Assert.Null(cleared!.Description);
    }

    [Fact]
    public async Task ProductsWithoutDescription_ContinueToWorkEverywhere()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await CreateWithDescriptionAsync(admin, "Legacy No Description", null);

        // Simulate a pre-existing row from the old schema, where the column held an empty string.
        await _factory.WithDbAsync(db =>
            db.Products.Where(p => p.Id == product.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Description, "")));

        var (customer, _) = await _factory.RegisterCustomerAsync();
        var detail = await (await customer.GetAsync($"/api/products/{product.Id}")).ReadAsync<ProductDto>();
        Assert.True(string.IsNullOrEmpty(detail!.Description));
        var list = await (await customer.GetAsync("/api/products?search=Legacy No Description")).ReadAsync<PagedResult<ProductListItemDto>>();
        Assert.Single(list!.Items);
        Assert.Equal(HttpStatusCode.OK, (await customer.PostJsonAsync("/api/cart/items", new AddCartItemRequest(product.Id, 1, null, null))).StatusCode);

        // Seeded starter products have no description and are still listed for the admin.
        var seeded = await (await admin.GetAsync("/api/products?search=Oats Biscuits")).ReadAsync<PagedResult<ProductListItemDto>>();
        Assert.Null(Assert.Single(seeded!.Items, p => p.Name == "Oats Biscuits").Description);
    }

    private static readonly string[] StarterProducts =
        { "Butter Biscuits", "Half Moon Biscuits", "Cupcakes", "Oats Biscuits", "Chocolate Biscuits" };

    [Fact]
    public async Task StarterProducts_AreSeededWithoutPricesOrStock_AndHiddenFromCustomersUntilConfigured()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var adminList = (await (await admin.GetAsync("/api/products?pageSize=100")).ReadAsync<PagedResult<ProductListItemDto>>())!;

        foreach (var name in StarterProducts)
        {
            var seeded = Assert.Single(adminList.Items, p => p.Name == name);
            Assert.Equal(0m, seeded.Price);
            Assert.Equal(0, seeded.AvailableQuantity);
            Assert.False(seeded.IsAvailable);
        }

        var customerList = (await (await _factory.CreateClient().GetAsync("/api/products?pageSize=100")).ReadAsync<PagedResult<ProductListItemDto>>())!;
        Assert.DoesNotContain(customerList.Items, p => StarterProducts.Contains(p.Name));

        // The admin supplies the real price and stock, which makes the product sellable.
        var cupcakes = adminList.Items.Single(p => p.Name == "Cupcakes");
        var update = new SaveProductRequest("Cupcakes", "Fresh", cupcakes.CategoryId, 45m, 12, "box", true, true, new List<string> { "Wheat flour", "Sugar" });
        Assert.Equal(HttpStatusCode.OK, (await admin.PutJsonAsync($"/api/products/{cupcakes.Id}", update)).StatusCode);
        var visible = (await (await _factory.CreateClient().GetAsync("/api/products?pageSize=100")).ReadAsync<PagedResult<ProductListItemDto>>())!;
        Assert.Contains(visible.Items, p => p.Name == "Cupcakes" && p.Price == 45m);
    }

    [Fact]
    public async Task Categories_AreSeeded()
    {
        var categories = await (await _factory.CreateClient().GetAsync("/api/categories")).ReadAsync<List<CategoryDto>>();

        Assert.Equal(
            new[] { "Butter Biscuits", "Half Moon Biscuits", "Cupcakes", "Oats Biscuits", "Chocolate Biscuits" },
            categories!.Select(c => c.Name).ToArray());
    }

    [Fact]
    public async Task Admin_CanCreateReadUpdateAndDeleteProduct()
    {
        var admin = await _factory.CreateAdminClientAsync();

        var created = await TestData.CreateProductAsync(admin, "Crud Cookie", 99.5m, 12, categoryId: 2);
        Assert.Equal("Half Moon Biscuits", created.CategoryName);
        Assert.Equal(99.5m, created.Price);
        Assert.Equal(new[] { "Wheat flour", "Butter", "Sugar" }, created.Ingredients);

        var update = new SaveProductRequest("Crud Cookie v2", "Better", 3, 110m, 7, "pack", true, false, new List<string> { "Oats" });
        var updated = await (await admin.PutJsonAsync($"/api/products/{created.Id}", update)).ReadAsync<ProductDto>();
        Assert.Equal("Crud Cookie v2", updated!.Name);
        Assert.Equal("Cupcakes", updated.CategoryName);
        Assert.Equal(new[] { "Oats" }, updated.Ingredients);
        Assert.False(updated.AllowSpecialInstructions);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/products/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/products/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/products/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task CreateProduct_ValidatesInput()
    {
        var admin = await _factory.CreateAdminClientAsync();

        var bad = await admin.PostJsonAsync("/api/products",
            new SaveProductRequest("", null, 1, -5m, -1, "", true, true, null));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);

        var badCategory = await admin.PostJsonAsync("/api/products",
            new SaveProductRequest("X", null, 999, 10m, 1, "box", true, true, null));
        Assert.Equal(HttpStatusCode.BadRequest, badCategory.StatusCode);

        var tooPrecise = await admin.PostJsonAsync("/api/products",
            new SaveProductRequest("X", null, 1, 10.123m, 1, "box", true, true, null));
        Assert.Equal(HttpStatusCode.BadRequest, tooPrecise.StatusCode);
    }

    [Fact]
    public async Task ProductWriteEndpoints_RequireAdmin()
    {
        var (customer, _) = await _factory.RegisterCustomerAsync();
        var anonymous = _factory.CreateClient();
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Guarded");
        var body = new SaveProductRequest("N", null, 1, 10m, 1, "box", true, true, null);

        foreach (var (client, expected) in new[] { (customer, HttpStatusCode.Forbidden), (anonymous, HttpStatusCode.Unauthorized) })
        {
            Assert.Equal(expected, (await client.PostJsonAsync("/api/products", body)).StatusCode);
            Assert.Equal(expected, (await client.PutJsonAsync($"/api/products/{product.Id}", body)).StatusCode);
            Assert.Equal(expected, (await client.DeleteAsync($"/api/products/{product.Id}")).StatusCode);
            Assert.Equal(expected, (await client.PatchJsonAsync($"/api/products/{product.Id}/stock", new UpdateStockRequest(5, null, null))).StatusCode);
            Assert.Equal(expected, (await client.PostAsync($"/api/products/{product.Id}/images",
                TestData.FileContent(TestData.Png, "a.png", "image/png"))).StatusCode);
        }
    }

    [Fact]
    public async Task Customers_OnlySeeAvailableProducts_AdminSeesAll()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var hidden = await TestData.CreateProductAsync(admin, "Hidden Item", isAvailable: false);
        var shown = await TestData.CreateProductAsync(admin, "Shown Item");
        var (customer, _) = await _factory.RegisterCustomerAsync();

        var customerList = await (await customer.GetAsync("/api/products?pageSize=100")).ReadAsync<PagedResult<ProductListItemDto>>();
        Assert.Contains(customerList!.Items, p => p.Id == shown.Id);
        Assert.DoesNotContain(customerList.Items, p => p.Id == hidden.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.GetAsync($"/api/products/{hidden.Id}")).StatusCode);

        var adminList = await (await admin.GetAsync("/api/products?pageSize=100")).ReadAsync<PagedResult<ProductListItemDto>>();
        Assert.Contains(adminList!.Items, p => p.Id == hidden.Id);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/products/{hidden.Id}")).StatusCode);

        // Public browsing without a token.
        Assert.Equal(HttpStatusCode.OK, (await _factory.CreateClient().GetAsync($"/api/products/{shown.Id}")).StatusCode);
    }

    [Fact]
    public async Task List_FiltersByCategoryAndSearch_AndPages()
    {
        var admin = await _factory.CreateAdminClientAsync();
        await TestData.CreateProductAsync(admin, "Zesty Oat Bite", categoryId: 4);
        await TestData.CreateProductAsync(admin, "Zesty Choco Bite", categoryId: 5);

        var oats = await (await admin.GetAsync("/api/products?categoryId=4&search=Zesty")).ReadAsync<PagedResult<ProductListItemDto>>();
        Assert.All(oats!.Items, p => Assert.Equal(4, p.CategoryId));
        Assert.Contains(oats.Items, p => p.Name == "Zesty Oat Bite");

        var paged = await (await admin.GetAsync("/api/products?search=Zesty&page=1&pageSize=1")).ReadAsync<PagedResult<ProductListItemDto>>();
        Assert.Single(paged!.Items);
        Assert.True(paged.TotalCount >= 2);
    }

    [Fact]
    public async Task Stock_SetAdjustAndGuardAgainstNegative()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Stock Item", quantity: 5);

        var rr = await admin.PatchJsonAsync($"/api/products/{product.Id}/stock", new UpdateStockRequest(20, null, null)); Assert.True(rr.IsSuccessStatusCode, await rr.Content.ReadAsStringAsync()); var set = await rr.ReadAsync<ProductDto>();
        Assert.Equal(20, set!.AvailableQuantity);

        var adjusted = await (await admin.PatchJsonAsync($"/api/products/{product.Id}/stock", new UpdateStockRequest(null, -15, null))).ReadAsync<ProductDto>();
        Assert.Equal(5, adjusted!.AvailableQuantity);

        var tooMuch = await admin.PatchJsonAsync($"/api/products/{product.Id}/stock", new UpdateStockRequest(null, -6, null));
        Assert.Equal(HttpStatusCode.Conflict, tooMuch.StatusCode);

        var both = await admin.PatchJsonAsync($"/api/products/{product.Id}/stock", new UpdateStockRequest(1, 1, null));
        Assert.Equal(HttpStatusCode.BadRequest, both.StatusCode);

        var disabled = await (await admin.PatchJsonAsync($"/api/products/{product.Id}/stock", new UpdateStockRequest(null, null, false))).ReadAsync<ProductDto>();
        Assert.False(disabled!.IsAvailable);
        Assert.False(disabled.InStock);
        Assert.Equal(5, disabled.AvailableQuantity);
    }

    [Fact]
    public async Task Ingredients_CanBeReplaced_AndAreVisibleToCustomers()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Ingredient Item");

        var response = await admin.PutJsonAsync($"/api/products/{product.Id}/ingredients",
            new ReplaceIngredientsRequest(new List<string> { "Wheat flour", " Cashew ", "cashew", "Milk" }));
        var updated = await response.ReadAsync<ProductDto>();
        Assert.Equal(new[] { "Wheat flour", "Cashew", "Milk" }, updated!.Ingredients);

        var (customer, _) = await _factory.RegisterCustomerAsync();
        var seen = await (await customer.GetAsync($"/api/products/{product.Id}")).ReadAsync<ProductDto>();
        Assert.Equal(new[] { "Wheat flour", "Cashew", "Milk" }, seen!.Ingredients);
    }

    [Fact]
    public async Task Customisation_IsConfiguredPerProduct_AndInactiveOptionsAreHiddenFromCustomers()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var sweet = await TestData.CreateProductAsync(admin, "Sweet Item");
        var salty = await TestData.CreateProductAsync(admin, "Salty Item");
        var plain = await TestData.CreateProductAsync(admin, "Plain Item");

        var sugar = await TestData.AddGroupAsync(admin, sweet.Id, "Sugar level", true, "Regular Sugar", "Less Sugar", "Sugar-Free");
        await TestData.AddGroupAsync(admin, salty.Id, "Salt level", false, "Regular Salt", "Less Salt");

        // Sugar-Free is only offered when the admin enables it for that product.
        var sugarFree = sugar.Options.Single(o => o.Name == "Sugar-Free");
        var deactivate = await admin.PutJsonAsync($"/api/products/{sweet.Id}/customisation-groups/{sugar.Id}/options/{sugarFree.Id}",
            new UpdateCustomisationOptionRequest("Sugar-Free", 2, false));
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        var customer = _factory.CreateClient();
        var sweetView = await (await customer.GetAsync($"/api/products/{sweet.Id}")).ReadAsync<ProductDto>();
        var group = Assert.Single(sweetView!.CustomisationGroups);
        Assert.Equal(new[] { "Regular Sugar", "Less Sugar" }, group.Options.Select(o => o.Name).ToArray());

        var saltyView = await (await customer.GetAsync($"/api/products/{salty.Id}")).ReadAsync<ProductDto>();
        Assert.Equal("Salt level", Assert.Single(saltyView!.CustomisationGroups).Name);
        Assert.DoesNotContain(saltyView.CustomisationGroups.SelectMany(g => g.Options), o => o.Name.Contains("Sugar"));

        var plainView = await (await customer.GetAsync($"/api/products/{plain.Id}")).ReadAsync<ProductDto>();
        Assert.Empty(plainView!.CustomisationGroups);

        // Admin still sees the inactive option.
        var adminView = await (await admin.GetAsync($"/api/products/{sweet.Id}")).ReadAsync<ProductDto>();
        Assert.Equal(3, adminView!.CustomisationGroups.Single().Options.Count);
    }

    [Fact]
    public async Task Customisation_RejectsDuplicatesAndUnknownGroups()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Dup Item");
        var group = await TestData.AddGroupAsync(admin, product.Id, "Sugar level", false, "Regular Sugar");

        var dupGroup = await admin.PostJsonAsync($"/api/products/{product.Id}/customisation-groups",
            new CreateCustomisationGroupRequest("sugar LEVEL", false, 0, null));
        Assert.Equal(HttpStatusCode.Conflict, dupGroup.StatusCode);

        var dupOption = await admin.PostJsonAsync($"/api/products/{product.Id}/customisation-groups/{group.Id}/options",
            new CreateCustomisationOptionRequest("regular sugar", 0));
        Assert.Equal(HttpStatusCode.Conflict, dupOption.StatusCode);

        var otherProduct = await TestData.CreateProductAsync(admin, "Other Item");
        var wrongProduct = await admin.DeleteAsync($"/api/products/{otherProduct.Id}/customisation-groups/{group.Id}");
        Assert.Equal(HttpStatusCode.NotFound, wrongProduct.StatusCode);

        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.DeleteAsync($"/api/products/{product.Id}/customisation-groups/{group.Id}")).StatusCode);
    }

    // ---------- Image upload ----------

    [Theory]
    [InlineData("image/png", "photo.png")]
    [InlineData("image/jpeg", "photo.jpg")]
    [InlineData("image/webp", "photo.webp")]
    public async Task UploadImage_AcceptsRealImages_AndStoresUnderServerGeneratedName(string contentType, string clientName)
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Img " + contentType);
        var bytes = contentType switch { "image/png" => TestData.Png, "image/jpeg" => TestData.Jpeg, _ => TestData.WebP };

        var response = await admin.PostAsync($"/api/products/{product.Id}/images", TestData.FileContent(bytes, clientName, contentType));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var dto = await response.ReadAsync<ProductDto>();
        var image = Assert.Single(dto!.Images);
        Assert.True(image.IsPrimary);
        Assert.DoesNotContain(Path.GetFileNameWithoutExtension(clientName), image.Url);
        Assert.StartsWith("/uploads/", image.Url);

        var onDisk = Directory.GetFiles(_factory.UploadRoot).Select(Path.GetFileName);
        Assert.Contains(Uri.UnescapeDataString(image.Url["/uploads/".Length..]), onDisk);
    }

    [Fact]
    public async Task UploadImage_RejectsNonImageContent_EvenWithImageNameAndType()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Evil upload");
        var script = System.Text.Encoding.UTF8.GetBytes("<script>alert(1)</script>");

        var fakePng = await admin.PostAsync($"/api/products/{product.Id}/images", TestData.FileContent(script, "evil.png", "image/png"));
        Assert.Equal(HttpStatusCode.BadRequest, fakePng.StatusCode);

        var exe = await admin.PostAsync($"/api/products/{product.Id}/images",
            TestData.FileContent(new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03 }, "virus.jpg", "image/jpeg"));
        Assert.Equal(HttpStatusCode.BadRequest, exe.StatusCode);

        var empty = await admin.PostAsync($"/api/products/{product.Id}/images", TestData.FileContent(Array.Empty<byte>(), "e.png", "image/png"));
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

        var after = await (await admin.GetAsync($"/api/products/{product.Id}")).ReadAsync<ProductDto>();
        Assert.Empty(after!.Images);
    }

    [Fact]
    public async Task UploadImage_RejectsDeclaredTypeThatDoesNotMatchContent_AndDisallowedTypes()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Mismatch");

        var mismatch = await admin.PostAsync($"/api/products/{product.Id}/images", TestData.FileContent(TestData.Png, "a.png", "image/jpeg"));
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);

        // GIF header is a real image but not an allowed format.
        var gif = await admin.PostAsync($"/api/products/{product.Id}/images",
            TestData.FileContent("GIF89a\x01\0\x01\0"u8.ToArray(), "a.gif", "image/gif"));
        Assert.Equal(HttpStatusCode.BadRequest, gif.StatusCode);
    }

    [Fact]
    public async Task UploadImage_RejectsFilesOverConfiguredLimit()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var product = await TestData.CreateProductAsync(admin, "Too big");
        var big = TestData.Png.Concat(new byte[25_000]).ToArray(); // limit is 20,000 bytes in the test host

        var response = await admin.PostAsync($"/api/products/{product.Id}/images", TestData.FileContent(big, "big.png", "image/png"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UploadImage_ToUnknownProduct_Returns404_AndDeleteRemovesFile()
    {
        var admin = await _factory.CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.PostAsync("/api/products/999999/images", TestData.FileContent(TestData.Png, "a.png", "image/png"))).StatusCode);

        var product = await TestData.CreateProductAsync(admin, "Delete image");
        var dto = await (await admin.PostAsync($"/api/products/{product.Id}/images",
            TestData.FileContent(TestData.Png, "a.png", "image/png"))).ReadAsync<ProductDto>();
        var image = dto!.Images.Single();
        var fileName = Uri.UnescapeDataString(image.Url["/uploads/".Length..]);
        Assert.True(File.Exists(Path.Combine(_factory.UploadRoot, fileName)));

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/products/{product.Id}/images/{image.Id}")).StatusCode);
        Assert.False(File.Exists(Path.Combine(_factory.UploadRoot, fileName)));
    }
}
