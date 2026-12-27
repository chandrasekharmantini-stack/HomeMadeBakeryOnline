using System.Net.Http.Headers;
using Bakery.Application.Dtos;

namespace Bakery.Tests.Infrastructure;

public static class TestData
{
    public static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    public static readonly byte[] Jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0xFF, 0xD9 };

    public static readonly byte[] WebP = "RIFF\u0010\0\0\0WEBPVP8 "u8.ToArray().Concat(new byte[8]).ToArray();

    public static async Task<ProductDto> CreateProductAsync(
        HttpClient admin,
        string name = "Butter Cookies",
        decimal price = 120m,
        int quantity = 10,
        int categoryId = 1,
        bool isAvailable = true,
        bool allowSpecialInstructions = true,
        List<string>? ingredients = null)
    {
        var response = await admin.PostJsonAsync("/api/products", new SaveProductRequest(
            name, "Tasty " + name, categoryId, price, quantity, "box", isAvailable, allowSpecialInstructions,
            ingredients ?? new List<string> { "Wheat flour", "Butter", "Sugar" }));
        response.EnsureSuccessStatusCode();
        return (await response.ReadAsync<ProductDto>())!;
    }

    public static async Task<CustomisationGroupDto> AddGroupAsync(
        HttpClient admin, int productId, string name, bool required, params string[] options)
    {
        var response = await admin.PostJsonAsync($"/api/products/{productId}/customisation-groups",
            new CreateCustomisationGroupRequest(name, required, 0,
                options.Select((o, i) => new OptionInput(o, i)).ToList()));
        response.EnsureSuccessStatusCode();
        return (await response.ReadAsync<CustomisationGroupDto>())!;
    }

    public static MultipartFormDataContent FileContent(byte[] bytes, string fileName, string contentType)
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        content.Add(file, "file", fileName);
        return content;
    }
}
