using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Infrastructure.Identity;

internal sealed class IdentityService : IIdentityService
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly TimeProvider _clock;
    private readonly IAdminConfigurationService _adminConfiguration;

    public IdentityService(
        UserManager<ApplicationUser> users, TimeProvider clock, IAdminConfigurationService adminConfiguration)
    {
        _users = users;
        _clock = clock;
        _adminConfiguration = adminConfiguration;
    }

    public async Task<(IdentityOperationResult Result, UserInfo? User)> RegisterCustomerAsync(
        string fullName, string email, string mobileNumber, string password, bool productUpdatesOptIn, CancellationToken ct)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            PhoneNumber = mobileNumber,
            FullName = fullName,
            IsActive = true,
            ProductUpdatesOptIn = productUpdatesOptIn,
            CreatedAt = _clock.GetUtcNow().UtcDateTime
        };

        try
        {
            var create = await _users.CreateAsync(user, password);
            if (!create.Succeeded)
            {
                return (IdentityOperationResult.Failure(create.Errors.Select(e => e.Description).ToArray()), null);
            }
        }
        catch (DbUpdateException)
        {
            // A concurrent registration won the unique index on email or mobile number.
            return (IdentityOperationResult.Failure("An account with this email or mobile number already exists."), null);
        }

        // Role is fixed by the server; clients can never choose it.
        var role = await _users.AddToRoleAsync(user, Roles.Customer);
        if (!role.Succeeded)
        {
            await _users.DeleteAsync(user);
            return (IdentityOperationResult.Failure("Could not assign customer role."), null);
        }

        return (IdentityOperationResult.Success(), await ToInfoAsync(user));
    }

    public async Task<CredentialCheckResult> CheckCredentialsAsync(string email, string password, CancellationToken ct)
    {
        var user = await _users.FindByEmailAsync(email);
        if (user is null || !user.IsActive)
        {
            return new CredentialCheckResult(CredentialStatus.Invalid, null);
        }

        if (await _users.IsLockedOutAsync(user))
        {
            return new CredentialCheckResult(CredentialStatus.LockedOut, null);
        }

        if (!await _users.CheckPasswordAsync(user, password))
        {
            await _users.AccessFailedAsync(user);
            return await _users.IsLockedOutAsync(user)
                ? new CredentialCheckResult(CredentialStatus.LockedOut, null)
                : new CredentialCheckResult(CredentialStatus.Invalid, null);
        }

        await _users.ResetAccessFailedCountAsync(user);
        return new CredentialCheckResult(CredentialStatus.Valid, await ToInfoAsync(user));
    }

    public async Task<UserInfo?> GetByIdAsync(Guid userId, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        return user is null || !user.IsActive ? null : await ToInfoAsync(user);
    }

    // The active admin address is reserved even if its account has not been bootstrapped yet.
    public async Task<bool> EmailExistsAsync(string email, CancellationToken ct)
    {
        var adminEmail = await _adminConfiguration.GetAdminEmailAsync(ct);
        return (!string.IsNullOrWhiteSpace(adminEmail) &&
                EmailNormalizer.Normalize(email) == EmailNormalizer.Normalize(adminEmail)) ||
               await _users.FindByEmailAsync(email) is not null;
    }

    public Task<bool> MobileExistsAsync(string normalizedMobile, CancellationToken ct) =>
        _users.Users.AnyAsync(u => u.PhoneNumber == normalizedMobile, ct);

    public async Task<PasswordResetTokenResult?> GeneratePasswordResetTokenAsync(string email, CancellationToken ct)
    {
        var user = await _users.FindByEmailAsync(email);
        if (user is null || !user.IsActive) return null;

        var token = await _users.GeneratePasswordResetTokenAsync(user);
        return new PasswordResetTokenResult(await ToInfoAsync(user), token);
    }

    public async Task<IdentityOperationResult> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken ct)
    {
        var user = await _users.FindByEmailAsync(email);
        if (user is null || !user.IsActive)
        {
            return IdentityOperationResult.Failure("The reset link is invalid or has expired.");
        }

        var result = await _users.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded)
        {
            // Password-policy errors are safe to show; token errors are collapsed into one generic message.
            var policy = result.Errors.Where(e => e.Code.StartsWith("Password", StringComparison.Ordinal)).Select(e => e.Description).ToArray();
            return IdentityOperationResult.Failure(policy.Length > 0 ? policy : new[] { "The reset link is invalid or has expired." });
        }

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await _users.UpdateAsync(user);
        }

        // ResetPasswordAsync rotates the security stamp, which invalidates all previously issued JWTs.
        await _users.ResetAccessFailedCountAsync(user);
        await _users.SetLockoutEndDateAsync(user, null);
        return IdentityOperationResult.Success();
    }

    public async Task<IdentityOperationResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive) return IdentityOperationResult.Failure("User not found.");

        var result = await _users.ChangePasswordAsync(user, currentPassword, newPassword);
        if (!result.Succeeded)
        {
            return IdentityOperationResult.Failure(result.Errors.Select(e => e.Description).ToArray());
        }

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await _users.UpdateAsync(user);
        }

        return IdentityOperationResult.Success();
    }

    public async Task<bool> IsSecurityStampCurrentAsync(Guid userId, string securityStamp, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString());
        return user is not null && user.IsActive && string.Equals(user.SecurityStamp, securityStamp, StringComparison.Ordinal);
    }

    public async Task SetProductUpdatesOptInAsync(Guid userId, bool optIn, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(userId.ToString()) ?? throw new NotFoundException("User not found.");
        if (user.ProductUpdatesOptIn == optIn) return;

        user.ProductUpdatesOptIn = optIn;
        var result = await _users.UpdateAsync(user);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Could not save notification preferences.");
        }
    }

    public async Task<IReadOnlyList<ProductUpdateSubscriber>> GetProductUpdateSubscribersAsync(CancellationToken ct)
    {
        // Admins never receive customer marketing emails, even if the flag were somehow set on their row.
        var customers = await _users.GetUsersInRoleAsync(Roles.Customer);
        return customers
            .Where(u => u.IsActive && u.ProductUpdatesOptIn && !string.IsNullOrWhiteSpace(u.Email))
            .Select(u => new ProductUpdateSubscriber(u.Id, u.FullName, u.Email!))
            .ToList();
    }

    private async Task<UserInfo> ToInfoAsync(ApplicationUser user) =>
        new(user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            user.PhoneNumber ?? string.Empty,
            (await _users.GetRolesAsync(user)).ToList(),
            user.SecurityStamp ?? string.Empty,
            user.MustChangePassword,
            user.ProductUpdatesOptIn);
}
