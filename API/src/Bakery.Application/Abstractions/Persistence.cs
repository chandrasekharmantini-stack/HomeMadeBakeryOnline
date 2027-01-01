using Bakery.Application.Common;
using Bakery.Domain.Entities;
using Bakery.Domain.Enums;

namespace Bakery.Application.Abstractions;

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct);

    /// <summary>
    /// Runs the operation inside a database transaction (retry-safe: the operation may execute more than once,
    /// so it must load its own state). Commits on success, rolls back on any exception.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> operation, CancellationToken ct);
}

public sealed record ProductQuery(
    int? CategoryId,
    string? Search,
    bool IncludeUnavailable,
    int Page,
    int PageSize);

public interface IProductRepository
{
    /// <summary>Returns a non-deleted product with category, ingredients, images and customisation groups.</summary>
    Task<Product?> GetDetailsAsync(int id, bool track, CancellationToken ct);
    Task<PagedResult<Product>> ListAsync(ProductQuery query, CancellationToken ct);
    Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken ct);
    void Add(Product product);

    /// <summary>Atomically takes stock; returns false if the product is unavailable or has insufficient stock.</summary>
    Task<bool> TryDecrementStockAsync(int productId, int quantity, DateTime utcNow, CancellationToken ct);
    Task IncrementStockAsync(int productId, int quantity, DateTime utcNow, CancellationToken ct);
    Task SetStockAsync(int productId, int quantity, DateTime utcNow, CancellationToken ct);

    /// <summary>Atomically adds a (possibly negative) delta; returns false if the result would be negative.</summary>
    Task<bool> TryAdjustStockAsync(int productId, int delta, DateTime utcNow, CancellationToken ct);
    Task SetAvailabilityAsync(int productId, bool isAvailable, DateTime utcNow, CancellationToken ct);

    Task<CustomisationGroup?> GetGroupAsync(int productId, int groupId, CancellationToken ct);
    Task<ProductImage?> GetImageAsync(int productId, int imageId, CancellationToken ct);
    void RemoveImage(ProductImage image);
    void RemoveGroup(CustomisationGroup group);
    void RemoveOption(CustomisationOption option);
}

public interface ICategoryRepository
{
    Task<IReadOnlyList<Category>> ListAsync(CancellationToken ct);
    Task<bool> ExistsAsync(int id, CancellationToken ct);
}

public interface ICartRepository
{
    /// <summary>Loads the customer's cart with items and products (tracked); creates an empty one when absent.</summary>
    Task<Cart> GetOrCreateAsync(Guid customerId, CancellationToken ct);
    void RemoveItem(CartItem item);
    void RemoveItems(IEnumerable<CartItem> items);
}

public interface IAddressRepository
{
    Task<IReadOnlyList<CustomerAddress>> ListAsync(Guid customerId, CancellationToken ct);
    Task<CustomerAddress?> GetOwnedAsync(int id, Guid customerId, CancellationToken ct);
    Task<int> CountAsync(Guid customerId, CancellationToken ct);
    void Add(CustomerAddress address);
    void Remove(CustomerAddress address);
    Task ClearDefaultAsync(Guid customerId, CancellationToken ct);
    Task<CustomerAddress?> GetMostRecentAsync(Guid customerId, CancellationToken ct);
}

public sealed record OrderQuery(OrderStatus? Status, DateTime? FromUtc, DateTime? ToUtc, string? Search, int Page, int PageSize);

public interface IOrderRepository
{
    void Add(Order order);
    Task<Order?> GetByIdAsync(int id, bool track, CancellationToken ct);
    Task<Order?> GetOwnedAsync(int id, Guid customerId, CancellationToken ct);
    Task<PagedResult<Order>> ListForCustomerAsync(Guid customerId, int page, int pageSize, CancellationToken ct);
    Task<PagedResult<Order>> ListAsync(OrderQuery query, CancellationToken ct);
    Task<bool> OrderNumberExistsAsync(string orderNumber, CancellationToken ct);
    void RemoveItem(OrderItem item);
    Task<IReadOnlyList<OrderStatusHistory>> GetHistoryAsync(int orderId, CancellationToken ct);
}

public interface IOrderRequestRepository
{
    void Add(OrderChangeRequest request);

    /// <summary>Loads a request tracked, scoped to its order so an id from another order never matches.</summary>
    Task<OrderChangeRequest?> GetAsync(int orderId, int requestId, bool track, CancellationToken ct);
    Task<bool> HasPendingAsync(int orderId, OrderRequestType type, CancellationToken ct);
    Task<IReadOnlyList<OrderChangeRequest>> ListForOrderAsync(int orderId, CancellationToken ct);
}

public sealed record EmailNotificationQuery(int? OrderId, EmailStatus? Status, int Page, int PageSize);

public interface IEmailNotificationRepository
{
    /// <summary>Queues a message unless one with the same deduplication key already exists.</summary>
    Task<bool> EnqueueAsync(EmailNotification message, CancellationToken ct);

    /// <summary>Atomically claims due messages for this worker (lock window prevents double sending).</summary>
    Task<IReadOnlyList<EmailNotification>> ClaimDueAsync(int batchSize, DateTime utcNow, TimeSpan lockDuration, CancellationToken ct);
    Task SaveAsync(EmailNotification message, CancellationToken ct);
    Task<PagedResult<EmailNotification>> ListAsync(EmailNotificationQuery query, CancellationToken ct);
}

public sealed record DashboardCounts(
    int TotalProducts,
    int AvailableProducts,
    int OutOfStockProducts,
    int TotalOrders,
    int PendingOrders,
    int ConfirmedOrders,
    int DeliveredOrders);

public interface IDashboardRepository
{
    Task<DashboardCounts> GetCountsAsync(CancellationToken ct);
    Task<IReadOnlyList<Order>> GetRecentOrdersAsync(int count, CancellationToken ct);
}
