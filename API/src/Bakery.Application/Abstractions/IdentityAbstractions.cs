namespace Bakery.Application.Abstractions;

public sealed record UserInfo(
    Guid Id,
    string FullName,
    string Email,
    string MobileNumber,
    IReadOnlyList<string> Roles,
    string SecurityStamp,
    bool MustChangePassword = false,
    bool ProductUpdatesOptIn = false);

public sealed record ProductUpdateSubscriber(Guid Id, string FullName, string Email);

public sealed record IdentityOperationResult(bool Succeeded, IReadOnlyList<string> Errors)
{
    public static IdentityOperationResult Success() => new(true, Array.Empty<string>());
    public static IdentityOperationResult Failure(params string[] errors) => new(false, errors);
}

public enum CredentialStatus
{
    Valid,
    Invalid,
    LockedOut
}

public sealed record CredentialCheckResult(CredentialStatus Status, UserInfo? User);

public sealed record PasswordResetTokenResult(UserInfo User, string Token);

/// <summary>Identity operations hidden from the Application layer (ASP.NET Core Identity lives in Infrastructure).</summary>
public interface IIdentityService
{
    /// <summary>Creates a user that is always placed in the Customer role.</summary>
    Task<(IdentityOperationResult Result, UserInfo? User)> RegisterCustomerAsync(
        string fullName, string email, string mobileNumber, string password, bool productUpdatesOptIn, CancellationToken ct);

    Task<CredentialCheckResult> CheckCredentialsAsync(string email, string password, CancellationToken ct);
    Task<UserInfo?> GetByIdAsync(Guid userId, CancellationToken ct);
    Task<bool> EmailExistsAsync(string email, CancellationToken ct);
    Task<bool> MobileExistsAsync(string normalizedMobile, CancellationToken ct);
    Task<PasswordResetTokenResult?> GeneratePasswordResetTokenAsync(string email, CancellationToken ct);
    Task<IdentityOperationResult> ResetPasswordAsync(string email, string token, string newPassword, CancellationToken ct);
    Task<IdentityOperationResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken ct);
    Task<bool> IsSecurityStampCurrentAsync(Guid userId, string securityStamp, CancellationToken ct);

    Task SetProductUpdatesOptInAsync(Guid userId, bool optIn, CancellationToken ct);

    /// <summary>Active customers who explicitly opted in to product update emails.</summary>
    Task<IReadOnlyList<ProductUpdateSubscriber>> GetProductUpdateSubscribersAsync(CancellationToken ct);
}

public sealed record AccessToken(string Token, string TokenId, DateTime ExpiresAtUtc);

public interface IJwtTokenService
{
    AccessToken Generate(UserInfo user);
}

public interface ITokenRevocationService
{
    Task RevokeAsync(string tokenId, DateTime expiresAtUtc, CancellationToken ct);
    Task<bool> IsRevokedAsync(string tokenId, CancellationToken ct);
}
