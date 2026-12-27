using Bakery.Application.Abstractions;
using Bakery.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Infrastructure.Persistence.Repositories;

internal sealed class CartRepository : ICartRepository
{
    private readonly AppDbContext _db;

    public CartRepository(AppDbContext db) => _db = db;

    public async Task<Cart> GetOrCreateAsync(Guid customerId, CancellationToken ct)
    {
        var cart = await _db.Carts.Include(c => c.Items).FirstOrDefaultAsync(c => c.CustomerId == customerId, ct);
        if (cart is not null) return cart;

        var now = DateTime.UtcNow;
        cart = new Cart { CustomerId = customerId, CreatedAt = now, UpdatedAt = now };
        _db.Carts.Add(cart);
        try
        {
            await _db.SaveChangesAsync(ct);
            return cart;
        }
        catch (DbUpdateException)
        {
            // Another request created the cart first (unique index on CustomerId).
            _db.Entry(cart).State = EntityState.Detached;
            return await _db.Carts.Include(c => c.Items).FirstAsync(c => c.CustomerId == customerId, ct);
        }
    }

    public void RemoveItem(CartItem item) => _db.CartItems.Remove(item);

    public void RemoveItems(IEnumerable<CartItem> items) => _db.CartItems.RemoveRange(items);
}

internal sealed class AddressRepository : IAddressRepository
{
    private readonly AppDbContext _db;

    public AddressRepository(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<CustomerAddress>> ListAsync(Guid customerId, CancellationToken ct) =>
        await _db.CustomerAddresses.AsNoTracking()
            .Where(a => a.CustomerId == customerId)
            .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id)
            .ToListAsync(ct);

    // Filtering by CustomerId here is what guarantees customers can only reach their own addresses.
    public Task<CustomerAddress?> GetOwnedAsync(int id, Guid customerId, CancellationToken ct) =>
        _db.CustomerAddresses.FirstOrDefaultAsync(a => a.Id == id && a.CustomerId == customerId, ct);

    public Task<int> CountAsync(Guid customerId, CancellationToken ct) =>
        _db.CustomerAddresses.CountAsync(a => a.CustomerId == customerId, ct);

    public void Add(CustomerAddress address) => _db.CustomerAddresses.Add(address);

    public void Remove(CustomerAddress address) => _db.CustomerAddresses.Remove(address);

    public Task ClearDefaultAsync(Guid customerId, CancellationToken ct) =>
        _db.CustomerAddresses.Where(a => a.CustomerId == customerId && a.IsDefault)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.IsDefault, false), ct);

    public Task<CustomerAddress?> GetMostRecentAsync(Guid customerId, CancellationToken ct) =>
        _db.CustomerAddresses.Where(a => a.CustomerId == customerId).OrderByDescending(a => a.Id).FirstOrDefaultAsync(ct);
}
