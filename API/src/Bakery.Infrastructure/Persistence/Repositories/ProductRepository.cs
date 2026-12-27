using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Infrastructure.Persistence.Repositories;

internal sealed class ProductRepository : IProductRepository
{
    private readonly AppDbContext _db;

    public ProductRepository(AppDbContext db) => _db = db;

    public Task<Product?> GetDetailsAsync(int id, bool track, CancellationToken ct)
    {
        var query = _db.Products
            .Where(p => p.Id == id && !p.IsDeleted)
            .Include(p => p.Category)
            .Include(p => p.Ingredients)
            .Include(p => p.Images)
            .Include(p => p.CustomisationGroups).ThenInclude(g => g.Options)
            .AsSplitQuery();

        return (track ? query : query.AsNoTracking()).FirstOrDefaultAsync(ct);
    }

    public async Task<PagedResult<Product>> ListAsync(ProductQuery query, CancellationToken ct)
    {
        var products = _db.Products.AsNoTracking().Where(p => !p.IsDeleted);

        if (!query.IncludeUnavailable) products = products.Where(p => p.IsAvailable);
        if (query.CategoryId.HasValue) products = products.Where(p => p.CategoryId == query.CategoryId.Value);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            products = products.Where(p => p.Name.Contains(term));
        }

        var total = await products.CountAsync(ct);
        var items = await products
            .Include(p => p.Category)
            .Include(p => p.Images)
            .OrderBy(p => p.CategoryId).ThenBy(p => p.Name).ThenBy(p => p.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .AsSplitQuery()
            .ToListAsync(ct);

        return new PagedResult<Product>(items, query.Page, query.PageSize, total);
    }

    public async Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct) =>
        await _db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && !p.IsDeleted)
            .Include(p => p.Ingredients)
            .Include(p => p.Images)
            .Include(p => p.CustomisationGroups).ThenInclude(g => g.Options)
            .AsSplitQuery()
            .ToListAsync(ct);

    // Evaluated client-side so it works on every provider (SQL Server and SQLite alike).
    private static Guid NewStamp() => Guid.NewGuid();

    public void Add(Product product) => _db.Products.Add(product);

    public async Task<bool> TryDecrementStockAsync(int productId, int quantity, DateTime utcNow, CancellationToken ct)
    {
        // Single atomic statement: the stock check and the decrement cannot be interleaved by another buyer.
        var rows = await _db.Products
            .Where(p => p.Id == productId && !p.IsDeleted && p.IsAvailable && p.AvailableQuantity >= quantity)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.AvailableQuantity, p => p.AvailableQuantity - quantity)
                .SetProperty(p => p.UpdatedAt, utcNow)
                .SetProperty(p => p.ConcurrencyStamp, NewStamp()), ct);
        return rows == 1;
    }

    public Task IncrementStockAsync(int productId, int quantity, DateTime utcNow, CancellationToken ct) =>
        _db.Products.Where(p => p.Id == productId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.AvailableQuantity, p => p.AvailableQuantity + quantity)
                .SetProperty(p => p.UpdatedAt, utcNow)
                .SetProperty(p => p.ConcurrencyStamp, NewStamp()), ct);

    public Task SetStockAsync(int productId, int quantity, DateTime utcNow, CancellationToken ct) =>
        _db.Products.Where(p => p.Id == productId && !p.IsDeleted)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.AvailableQuantity, quantity)
                .SetProperty(p => p.UpdatedAt, utcNow)
                .SetProperty(p => p.ConcurrencyStamp, NewStamp()), ct);

    public async Task<bool> TryAdjustStockAsync(int productId, int delta, DateTime utcNow, CancellationToken ct)
    {
        var rows = await _db.Products
            .Where(p => p.Id == productId && !p.IsDeleted && p.AvailableQuantity + delta >= 0)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.AvailableQuantity, p => p.AvailableQuantity + delta)
                .SetProperty(p => p.UpdatedAt, utcNow)
                .SetProperty(p => p.ConcurrencyStamp, NewStamp()), ct);
        return rows == 1;
    }

    public Task SetAvailabilityAsync(int productId, bool isAvailable, DateTime utcNow, CancellationToken ct) =>
        _db.Products.Where(p => p.Id == productId && !p.IsDeleted)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.IsAvailable, isAvailable)
                .SetProperty(p => p.UpdatedAt, utcNow)
                .SetProperty(p => p.ConcurrencyStamp, NewStamp()), ct);

    public Task<CustomisationGroup?> GetGroupAsync(int productId, int groupId, CancellationToken ct) =>
        _db.CustomisationGroups
            .Include(g => g.Options)
            .FirstOrDefaultAsync(g => g.Id == groupId && g.ProductId == productId
                                      && _db.Products.Any(p => p.Id == productId && !p.IsDeleted), ct);

    public Task<ProductImage?> GetImageAsync(int productId, int imageId, CancellationToken ct) =>
        _db.ProductImages.FirstOrDefaultAsync(i => i.Id == imageId && i.ProductId == productId, ct);

    public void RemoveImage(ProductImage image) => _db.ProductImages.Remove(image);
    public void RemoveGroup(CustomisationGroup group) => _db.CustomisationGroups.Remove(group);
    public void RemoveOption(CustomisationOption option) => _db.CustomisationOptions.Remove(option);
}

internal sealed class CategoryRepository : ICategoryRepository
{
    private readonly AppDbContext _db;

    public CategoryRepository(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<Category>> ListAsync(CancellationToken ct) =>
        await _db.Categories.AsNoTracking().OrderBy(c => c.Id).ToListAsync(ct);

    public Task<bool> ExistsAsync(int id, CancellationToken ct) => _db.Categories.AnyAsync(c => c.Id == id, ct);
}
