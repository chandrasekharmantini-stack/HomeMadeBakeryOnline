using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Domain.Entities;
using Bakery.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Infrastructure.Persistence.Repositories;

internal sealed class OrderRepository : IOrderRepository
{
    private readonly AppDbContext _db;

    public OrderRepository(AppDbContext db) => _db = db;

    public void Add(Order order) => _db.Orders.Add(order);

    public Task<Order?> GetByIdAsync(int id, bool track, CancellationToken ct)
    {
        var query = _db.Orders.Include(o => o.Items).Where(o => o.Id == id);
        return (track ? query : query.AsNoTracking()).FirstOrDefaultAsync(ct);
    }

    // The CustomerId predicate is the ownership check: another customer's order simply does not exist for the caller.
    public Task<Order?> GetOwnedAsync(int id, Guid customerId, CancellationToken ct) =>
        _db.Orders.AsNoTracking().Include(o => o.Items)
            .Where(o => o.Id == id && o.CustomerId == customerId)
            .FirstOrDefaultAsync(ct);

    public async Task<PagedResult<Order>> ListForCustomerAsync(Guid customerId, int page, int pageSize, CancellationToken ct)
    {
        var query = _db.Orders.AsNoTracking().Where(o => o.CustomerId == customerId);
        var total = await query.CountAsync(ct);
        var items = await query
            .Include(o => o.Items)
            .OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(ct);
        return new PagedResult<Order>(items, page, pageSize, total);
    }

    public async Task<PagedResult<Order>> ListAsync(OrderQuery filter, CancellationToken ct)
    {
        var query = _db.Orders.AsNoTracking().AsQueryable();
        if (filter.Status.HasValue) query = query.Where(o => o.OrderStatus == filter.Status.Value);
        if (filter.FromUtc.HasValue) query = query.Where(o => o.OrderDate >= filter.FromUtc.Value);
        if (filter.ToUtc.HasValue) query = query.Where(o => o.OrderDate <= filter.ToUtc.Value);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search;
            query = query.Where(o => o.OrderNumber.Contains(term) || o.CustomerNameSnapshot.Contains(term)
                                     || o.CustomerMobileSnapshot.Contains(term) || o.CustomerEmailSnapshot.Contains(term));
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .Include(o => o.Items)
            .OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id)
            .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize)
            .ToListAsync(ct);
        return new PagedResult<Order>(items, filter.Page, filter.PageSize, total);
    }

    public Task<bool> OrderNumberExistsAsync(string orderNumber, CancellationToken ct) =>
        _db.Orders.AnyAsync(o => o.OrderNumber == orderNumber, ct);

    public void RemoveItem(OrderItem item) => _db.OrderItems.Remove(item);

    public async Task<IReadOnlyList<OrderStatusHistory>> GetHistoryAsync(int orderId, CancellationToken ct) =>
        await _db.OrderStatusHistories.AsNoTracking()
            .Where(h => h.OrderId == orderId)
            .OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .ToListAsync(ct);
}

internal sealed class OrderRequestRepository : IOrderRequestRepository
{
    private readonly AppDbContext _db;

    public OrderRequestRepository(AppDbContext db) => _db = db;

    public void Add(OrderChangeRequest request) => _db.OrderChangeRequests.Add(request);

    public Task<OrderChangeRequest?> GetAsync(int orderId, int requestId, bool track, CancellationToken ct)
    {
        var query = _db.OrderChangeRequests.Where(r => r.Id == requestId && r.OrderId == orderId);
        return (track ? query : query.AsNoTracking()).FirstOrDefaultAsync(ct);
    }

    public Task<bool> HasPendingAsync(int orderId, OrderRequestType type, CancellationToken ct) =>
        _db.OrderChangeRequests.AnyAsync(r => r.OrderId == orderId && r.Type == type && r.Status == OrderRequestStatus.Pending, ct);

    public async Task<IReadOnlyList<OrderChangeRequest>> ListForOrderAsync(int orderId, CancellationToken ct) =>
        await _db.OrderChangeRequests.AsNoTracking()
            .Where(r => r.OrderId == orderId)
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .ToListAsync(ct);
}

internal sealed class DashboardRepository : IDashboardRepository
{
    private readonly AppDbContext _db;

    public DashboardRepository(AppDbContext db) => _db = db;

    public async Task<DashboardCounts> GetCountsAsync(CancellationToken ct)
    {
        var products = _db.Products.AsNoTracking().Where(p => !p.IsDeleted);
        var total = await products.CountAsync(ct);
        var available = await products.CountAsync(p => p.IsAvailable && p.AvailableQuantity > 0, ct);
        var outOfStock = await products.CountAsync(p => p.AvailableQuantity == 0, ct);

        var orderCounts = await _db.Orders.AsNoTracking()
            .GroupBy(o => o.OrderStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int Count(OrderStatus s) => orderCounts.FirstOrDefault(x => x.Status == s)?.Count ?? 0;
        return new DashboardCounts(
            total, available, outOfStock,
            orderCounts.Sum(x => x.Count), Count(OrderStatus.Pending), Count(OrderStatus.Confirmed), Count(OrderStatus.Delivered));
    }

    public async Task<IReadOnlyList<Order>> GetRecentOrdersAsync(int count, CancellationToken ct) =>
        await _db.Orders.AsNoTracking().Include(o => o.Items)
            .OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id)
            .Take(count)
            .ToListAsync(ct);
}
