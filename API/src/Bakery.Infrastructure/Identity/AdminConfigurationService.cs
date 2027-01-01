using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Domain.Entities;
using Bakery.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Infrastructure.Identity;

internal sealed class AdminConfigurationService : IAdminConfigurationService
{
    public const string AdminEmailKey = "AdminEmail";

    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IUnitOfWork _uow;
    private readonly TimeProvider _clock;

    public AdminConfigurationService(
        AppDbContext db, UserManager<ApplicationUser> users, IUnitOfWork uow, TimeProvider clock)
    {
        _db = db;
        _users = users;
        _uow = uow;
        _clock = clock;
    }

    public Task<string?> GetAdminEmailAsync(CancellationToken ct) =>
        _db.ApplicationSettings.AsNoTracking()
            .Where(s => s.SettingKey == AdminEmailKey && s.IsActive)
            .Select(s => s.SettingValue)
            .SingleOrDefaultAsync(ct);

    public async Task ChangeAdminEmailAsync(string email, CancellationToken ct)
    {
        var normalizedEmail = EmailNormalizer.Normalize(email);
        if (string.IsNullOrWhiteSpace(normalizedEmail))
        {
            throw new ArgumentException("An administrator email is required.", nameof(email));
        }

        await _uow.ExecuteInTransactionAsync(async token =>
        {
            var setting = await _db.ApplicationSettings
                .SingleOrDefaultAsync(s => s.SettingKey == AdminEmailKey && s.IsActive, token)
                ?? throw new NotFoundException("The active administrator setting was not found.");

            var currentEmail = EmailNormalizer.Normalize(setting.SettingValue);
            if (string.Equals(currentEmail, normalizedEmail, StringComparison.Ordinal))
            {
                return true;
            }

            var currentAdmin = await _users.FindByEmailAsync(currentEmail);
            if (currentAdmin is null || !currentAdmin.IsActive || !await _users.IsInRoleAsync(currentAdmin, Roles.Admin))
            {
                throw new ConflictException("The current administrator account is unavailable.");
            }

            var nextAdmin = await _users.FindByEmailAsync(normalizedEmail);
            if (nextAdmin is null || !nextAdmin.IsActive)
            {
                throw new ConflictException("The new administrator must be an existing active customer account.");
            }

            if (!await _users.IsInRoleAsync(nextAdmin, Roles.Customer) ||
                await _users.IsInRoleAsync(nextAdmin, Roles.Admin))
            {
                throw new ConflictException("The new administrator must be an existing customer account.");
            }

            var removed = await _users.RemoveFromRoleAsync(currentAdmin, Roles.Admin);
            if (!removed.Succeeded)
            {
                throw new InvalidOperationException("Could not remove the previous administrator role.");
            }

            var added = await _users.AddToRoleAsync(nextAdmin, Roles.Admin);
            if (!added.Succeeded)
            {
                throw new InvalidOperationException("Could not assign the administrator role.");
            }

            setting.Update(normalizedEmail, _clock.GetUtcNow().UtcDateTime);
            await _uow.SaveChangesAsync(token);
            return true;
        }, ct);
    }
}
