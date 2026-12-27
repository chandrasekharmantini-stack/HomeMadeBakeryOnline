using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Domain.Entities;

namespace Bakery.Application.Services;

public interface IAddressService
{
    Task<IReadOnlyList<AddressDto>> ListAsync(Guid customerId, CancellationToken ct);
    Task<AddressDto> GetAsync(Guid customerId, int id, CancellationToken ct);
    Task<AddressDto> AddAsync(Guid customerId, SaveAddressRequest request, CancellationToken ct);
    Task<AddressDto> UpdateAsync(Guid customerId, int id, SaveAddressRequest request, CancellationToken ct);
    Task DeleteAsync(Guid customerId, int id, CancellationToken ct);
    Task<AddressDto> SetDefaultAsync(Guid customerId, int id, CancellationToken ct);
}

public sealed class AddressService : IAddressService
{
    private const int MaxAddressesPerCustomer = 10;

    private readonly IAddressRepository _addresses;
    private readonly IUnitOfWork _uow;
    private readonly TimeProvider _clock;

    public AddressService(IAddressRepository addresses, IUnitOfWork uow, TimeProvider clock)
    {
        _addresses = addresses;
        _uow = uow;
        _clock = clock;
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<AddressDto>> ListAsync(Guid customerId, CancellationToken ct) =>
        (await _addresses.ListAsync(customerId, ct)).Select(ToDto).ToList();

    public async Task<AddressDto> GetAsync(Guid customerId, int id, CancellationToken ct) =>
        ToDto(await _addresses.GetOwnedAsync(id, customerId, ct) ?? throw new NotFoundException("Address not found."));

    public Task<AddressDto> AddAsync(Guid customerId, SaveAddressRequest request, CancellationToken ct) =>
        _uow.ExecuteInTransactionAsync(async token =>
        {
            var count = await _addresses.CountAsync(customerId, token);
            if (count >= MaxAddressesPerCustomer)
            {
                throw new BusinessRuleException($"You can save at most {MaxAddressesPerCustomer} addresses.");
            }

            // The first address is always the default.
            var makeDefault = request.IsDefault || count == 0;
            if (makeDefault) await _addresses.ClearDefaultAsync(customerId, token);

            var address = new CustomerAddress { CustomerId = customerId, CreatedAt = Now };
            Apply(address, request, Now);
            address.IsDefault = makeDefault;
            _addresses.Add(address);
            await _uow.SaveChangesAsync(token);
            return ToDto(address);
        }, ct);

    public Task<AddressDto> UpdateAsync(Guid customerId, int id, SaveAddressRequest request, CancellationToken ct) =>
        _uow.ExecuteInTransactionAsync(async token =>
        {
            var address = await _addresses.GetOwnedAsync(id, customerId, token) ?? throw new NotFoundException("Address not found.");
            Apply(address, request, Now);

            // A default address stays default until another one is chosen.
            if (request.IsDefault && !address.IsDefault)
            {
                await _addresses.ClearDefaultAsync(customerId, token);
                address.IsDefault = true;
            }

            await _uow.SaveChangesAsync(token);
            return ToDto(address);
        }, ct);

    public Task DeleteAsync(Guid customerId, int id, CancellationToken ct) =>
        _uow.ExecuteInTransactionAsync(async token =>
        {
            var address = await _addresses.GetOwnedAsync(id, customerId, token) ?? throw new NotFoundException("Address not found.");
            var wasDefault = address.IsDefault;
            _addresses.Remove(address);
            await _uow.SaveChangesAsync(token);

            if (wasDefault)
            {
                var next = await _addresses.GetMostRecentAsync(customerId, token);
                if (next is not null)
                {
                    next.IsDefault = true;
                    await _uow.SaveChangesAsync(token);
                }
            }

            return true;
        }, ct);

    public Task<AddressDto> SetDefaultAsync(Guid customerId, int id, CancellationToken ct) =>
        _uow.ExecuteInTransactionAsync(async token =>
        {
            // Clear first, then load: the entity must be read after the bulk update so its state is current.
            await _addresses.ClearDefaultAsync(customerId, token);
            var address = await _addresses.GetOwnedAsync(id, customerId, token) ?? throw new NotFoundException("Address not found.");
            address.IsDefault = true;
            await _uow.SaveChangesAsync(token);
            return ToDto(address);
        }, ct);

    private static void Apply(CustomerAddress address, SaveAddressRequest r, DateTime now)
    {
        address.AddressLine1 = r.AddressLine1.Trim();
        address.AddressLine2 = string.IsNullOrWhiteSpace(r.AddressLine2) ? null : r.AddressLine2.Trim();
        address.City = r.City.Trim();
        address.State = r.State.Trim();
        address.Pincode = r.Pincode.Trim();
        address.Landmark = string.IsNullOrWhiteSpace(r.Landmark) ? null : r.Landmark.Trim();
        address.AddressType = r.AddressType;
        address.UpdatedAt = now;
    }

    private static AddressDto ToDto(CustomerAddress a) =>
        new(a.Id, a.AddressLine1, a.AddressLine2, a.City, a.State, a.Pincode, a.Landmark, a.AddressType, a.IsDefault);
}
