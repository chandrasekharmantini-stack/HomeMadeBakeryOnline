using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Application.Options;
using Bakery.Domain.Entities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bakery.Application.Services;

public interface IProductService
{
    Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct);
    Task<PagedResult<ProductListItemDto>> ListAsync(int? categoryId, string? search, bool isAdmin, int page, int pageSize, CancellationToken ct);
    Task<ProductDto> GetAsync(int id, bool isAdmin, CancellationToken ct);
    Task<ProductDto> CreateAsync(SaveProductRequest request, CancellationToken ct);
    Task<ProductDto> UpdateAsync(int id, SaveProductRequest request, CancellationToken ct);
    Task DeleteAsync(int id, CancellationToken ct);
    Task<ProductDto> UpdateStockAsync(int id, UpdateStockRequest request, CancellationToken ct);
    Task<ProductDto> ReplaceIngredientsAsync(int id, ReplaceIngredientsRequest request, CancellationToken ct);
    Task<ProductDto> UploadImageAsync(int id, Stream content, string? declaredContentType, bool makePrimary, CancellationToken ct);
    Task DeleteImageAsync(int id, int imageId, CancellationToken ct);
}

public sealed class ProductService : IProductService
{
    private readonly IProductRepository _products;
    private readonly ICategoryRepository _categories;
    private readonly IUnitOfWork _uow;
    private readonly IImageStorage _storage;
    private readonly ImageUploadOptions _imageOptions;
    private readonly TimeProvider _clock;
    private readonly ILogger<ProductService> _logger;

    public ProductService(
        IProductRepository products,
        ICategoryRepository categories,
        IUnitOfWork uow,
        IImageStorage storage,
        IOptions<ImageUploadOptions> imageOptions,
        TimeProvider clock,
        ILogger<ProductService> logger)
    {
        _products = products;
        _categories = categories;
        _uow = uow;
        _storage = storage;
        _imageOptions = imageOptions.Value;
        _clock = clock;
        _logger = logger;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct) =>
        (await _categories.ListAsync(ct)).Select(c => new CategoryDto(c.Id, c.Name)).ToList();

    public async Task<PagedResult<ProductListItemDto>> ListAsync(
        int? categoryId, string? search, bool isAdmin, int page, int pageSize, CancellationToken ct)
    {
        var (p, size) = Paging.Normalize(page, pageSize);
        var result = await _products.ListAsync(
            new ProductQuery(categoryId, string.IsNullOrWhiteSpace(search) ? null : search.Trim(), isAdmin, p, size), ct);
        return new PagedResult<ProductListItemDto>(
            result.Items.Select(i => ProductMapping.ToListItem(i, _storage)).ToList(), result.Page, result.PageSize, result.TotalCount);
    }

    public async Task<ProductDto> GetAsync(int id, bool isAdmin, CancellationToken ct)
    {
        var product = await _products.GetDetailsAsync(id, track: false, ct);
        if (product is null || (!isAdmin && !product.IsAvailable))
        {
            throw new NotFoundException("Product not found.");
        }

        return ProductMapping.ToDto(product, _storage, isAdmin);
    }

    public async Task<ProductDto> CreateAsync(SaveProductRequest request, CancellationToken ct)
    {
        await EnsureCategoryAsync(request.CategoryId, ct);

        var product = Product.Create(
            request.Name, request.Description, request.CategoryId, request.Price,
            request.AvailableQuantity, request.Unit, request.IsAvailable, request.AllowSpecialInstructions, Now);
        if (request.Ingredients is not null)
        {
            product.ReplaceIngredients(request.Ingredients, Now);
        }

        _products.Add(product);
        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Product {ProductId} created", product.Id);

        return await GetAsync(product.Id, isAdmin: true, ct);
    }

    public async Task<ProductDto> UpdateAsync(int id, SaveProductRequest request, CancellationToken ct)
    {
        await EnsureCategoryAsync(request.CategoryId, ct);
        var product = await LoadTrackedAsync(id, ct);

        // Omitted (null) description keeps the stored one; an empty/whitespace string clears it.
        var description = request.Description ?? product.Description;
        product.Update(request.Name, description, request.CategoryId, request.Price,
            request.AvailableQuantity, request.Unit, request.IsAvailable, request.AllowSpecialInstructions, Now);
        if (request.Ingredients is not null)
        {
            product.ReplaceIngredients(request.Ingredients, Now);
        }

        await _uow.SaveChangesAsync(ct);
        return await GetAsync(id, isAdmin: true, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct)
    {
        // Soft delete: past orders and carts keep referencing the product row.
        var product = await LoadTrackedAsync(id, ct);
        product.MarkDeleted(Now);
        await _uow.SaveChangesAsync(ct);
        _logger.LogInformation("Product {ProductId} deleted", id);
    }

    public async Task<ProductDto> UpdateStockAsync(int id, UpdateStockRequest request, CancellationToken ct)
    {
        if (await _products.GetDetailsAsync(id, track: false, ct) is null)
        {
            throw new NotFoundException("Product not found.");
        }

        if (request.AvailableQuantity.HasValue)
        {
            await _products.SetStockAsync(id, request.AvailableQuantity.Value, Now, ct);
        }
        else if (request.AdjustBy.HasValue &&
                 !await _products.TryAdjustStockAsync(id, request.AdjustBy.Value, Now, ct))
        {
            throw new ConflictException("Stock cannot go below zero.");
        }

        if (request.IsAvailable.HasValue)
        {
            await _products.SetAvailabilityAsync(id, request.IsAvailable.Value, Now, ct);
        }

        return await GetAsync(id, isAdmin: true, ct);
    }

    public async Task<ProductDto> ReplaceIngredientsAsync(int id, ReplaceIngredientsRequest request, CancellationToken ct)
    {
        var product = await LoadTrackedAsync(id, ct);
        product.ReplaceIngredients(request.Ingredients, Now);
        await _uow.SaveChangesAsync(ct);
        return await GetAsync(id, isAdmin: true, ct);
    }

    public async Task<ProductDto> UploadImageAsync(
        int id, Stream content, string? declaredContentType, bool makePrimary, CancellationToken ct)
    {
        var product = await LoadTrackedAsync(id, ct);
        if (product.Images.Count >= _imageOptions.MaxImagesPerProduct)
        {
            throw new BusinessRuleException($"A product can have at most {_imageOptions.MaxImagesPerProduct} images.");
        }

        var bytes = await ReadBoundedAsync(content, _imageOptions.MaxFileSizeBytes, ct);
        if (bytes.Length == 0)
        {
            throw new RequestValidationException("file", "The uploaded file is empty.");
        }

        // Trust the bytes, not the client: the declared type must be allowed AND agree with the detected signature.
        var detected = ImageSignature.DetectContentType(bytes);
        if (detected is null || !ImageSignature.AllowedContentTypes.TryGetValue(detected, out var extension))
        {
            throw new RequestValidationException("file", "Only JPEG, PNG and WebP images are allowed.");
        }

        if (!string.Equals(declaredContentType, detected, StringComparison.OrdinalIgnoreCase))
        {
            throw new RequestValidationException("file", "The file content does not match its declared type.");
        }

        var storagePath = await _storage.SaveAsync(bytes, extension, ct);
        try
        {
            var isPrimary = makePrimary || product.Images.Count == 0;
            if (isPrimary)
            {
                foreach (var existing in product.Images) existing.IsPrimary = false;
            }

            product.Images.Add(new ProductImage
            {
                StoragePath = storagePath,
                ContentType = detected,
                SizeBytes = bytes.Length,
                IsPrimary = isPrimary,
                SortOrder = product.Images.Count,
                CreatedAt = Now
            });
            product.Touch(Now);
            await _uow.SaveChangesAsync(ct);
        }
        catch
        {
            await _storage.DeleteAsync(storagePath, CancellationToken.None);
            throw;
        }

        return await GetAsync(id, isAdmin: true, ct);
    }

    public async Task DeleteImageAsync(int id, int imageId, CancellationToken ct)
    {
        var image = await _products.GetImageAsync(id, imageId, ct) ?? throw new NotFoundException("Image not found.");
        var storagePath = image.StoragePath;
        var wasPrimary = image.IsPrimary;

        _products.RemoveImage(image);
        await _uow.SaveChangesAsync(ct);
        await _storage.DeleteAsync(storagePath, ct);

        if (wasPrimary)
        {
            var product = await LoadTrackedAsync(id, ct);
            var next = product.Images.OrderBy(i => i.SortOrder).FirstOrDefault();
            if (next is not null)
            {
                next.IsPrimary = true;
                await _uow.SaveChangesAsync(ct);
            }
        }
    }

    private async Task<Product> LoadTrackedAsync(int id, CancellationToken ct) =>
        await _products.GetDetailsAsync(id, track: true, ct) ?? throw new NotFoundException("Product not found.");

    private async Task EnsureCategoryAsync(int categoryId, CancellationToken ct)
    {
        if (!await _categories.ExistsAsync(categoryId, ct))
        {
            throw new RequestValidationException("categoryId", "Category does not exist.");
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream stream, long maxBytes, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > maxBytes)
            {
                throw new RequestValidationException("file", $"File exceeds the maximum size of {maxBytes / 1024} KB.");
            }
        }

        return buffer.ToArray();
    }
}
