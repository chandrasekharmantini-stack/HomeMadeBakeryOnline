using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Microsoft.Extensions.Logging;

namespace Bakery.Application.Services;

public interface IAuthService
{
    Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct);
    Task<ProfileDto> GetProfileAsync(Guid userId, CancellationToken ct);
    Task<ProfileDto> UpdatePreferencesAsync(Guid userId, UpdatePreferencesRequest request, CancellationToken ct);
    Task<AuthResponse> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct);
    Task LogoutAsync(string tokenId, DateTime expiresAtUtc, CancellationToken ct);
    Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct);
    Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct);
}

public sealed class AuthService : IAuthService
{
    private readonly IIdentityService _identity;
    private readonly IJwtTokenService _jwt;
    private readonly ITokenRevocationService _revocation;
    private readonly IEmailNotificationService _notifications;
    private readonly IUnitOfWork _uow;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IIdentityService identity,
        IJwtTokenService jwt,
        ITokenRevocationService revocation,
        IEmailNotificationService notifications,
        IUnitOfWork uow,
        ILogger<AuthService> logger)
    {
        _identity = identity;
        _jwt = jwt;
        _revocation = revocation;
        _notifications = notifications;
        _uow = uow;
        _logger = logger;
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = EmailNormalizer.Normalize(request.Email);
        if (!IndianMobile.TryNormalize(request.MobileNumber, out var mobile))
        {
            throw new RequestValidationException(nameof(request.MobileNumber), "Mobile number is invalid.");
        }

        var user = await _uow.ExecuteInTransactionAsync(async token =>
        {
            if (await _identity.EmailExistsAsync(email, token))
            {
                throw new ConflictException("An account with this email already exists.");
            }

            if (await _identity.MobileExistsAsync(mobile, token))
            {
                throw new ConflictException("An account with this mobile number already exists.");
            }

            var (result, registeredUser) = await _identity.RegisterCustomerAsync(
                request.FullName.Trim(), email, mobile, request.Password, request.ProductUpdatesOptIn, token);
            if (!result.Succeeded || registeredUser is null)
            {
                throw new RequestValidationException("Registration", result.Errors.Count > 0
                    ? string.Join(" ", result.Errors)
                    : "Registration failed.");
            }

            await _notifications.QueueCustomerRegisteredAsync(registeredUser, token);
            await _uow.SaveChangesAsync(token);
            return registeredUser;
        }, ct);

        _logger.LogInformation("Customer registered {UserId}", user.Id);
        return BuildAuthResponse(user);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var check = await _identity.CheckCredentialsAsync(EmailNormalizer.Normalize(request.Email), request.Password, ct);
        switch (check.Status)
        {
            case CredentialStatus.Valid when check.User is not null:
                _logger.LogInformation("User logged in {UserId}", check.User.Id);
                return BuildAuthResponse(check.User);
            case CredentialStatus.LockedOut:
                _logger.LogWarning("Login attempt on locked-out account");
                throw new AuthenticationFailedException("Too many failed attempts. Please try again later.");
            default:
                throw new AuthenticationFailedException("Invalid email or password.");
        }
    }

    public async Task<ProfileDto> GetProfileAsync(Guid userId, CancellationToken ct)
    {
        var user = await _identity.GetByIdAsync(userId, ct) ?? throw new NotFoundException("User not found.");
        return ToProfile(user);
    }

    public async Task<ProfileDto> UpdatePreferencesAsync(Guid userId, UpdatePreferencesRequest request, CancellationToken ct)
    {
        await _identity.SetProductUpdatesOptInAsync(userId, request.ProductUpdates, ct);
        return await GetProfileAsync(userId, ct);
    }

    public async Task<AuthResponse> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct)
    {
        var result = await _identity.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword, ct);
        if (!result.Succeeded)
        {
            throw new RequestValidationException("password", string.Join(" ", result.Errors));
        }

        // Re-read the user: the password change rotated the security stamp, so the new token must carry the fresh one.
        var user = await _identity.GetByIdAsync(userId, ct) ?? throw new NotFoundException("User not found.");
        _logger.LogInformation("Password changed for {UserId}", userId);
        return BuildAuthResponse(user);
    }

    public Task LogoutAsync(string tokenId, DateTime expiresAtUtc, CancellationToken ct) =>
        _revocation.RevokeAsync(tokenId, expiresAtUtc, ct);

    public async Task ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken ct)
    {
        // Always succeeds from the caller's perspective so account existence is not revealed.
        var result = await _identity.GeneratePasswordResetTokenAsync(EmailNormalizer.Normalize(request.Email), ct);
        if (result is null)
        {
            _logger.LogInformation("Password reset requested for an unknown email");
            return;
        }

        await _notifications.QueuePasswordResetAsync(result.User, result.Token, ct);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        var result = await _identity.ResetPasswordAsync(EmailNormalizer.Normalize(request.Email), request.Token, request.NewPassword, ct);
        if (!result.Succeeded)
        {
            throw new RequestValidationException("Token", result.Errors.Count > 0
                ? string.Join(" ", result.Errors)
                : "The reset link is invalid or has expired.");
        }
    }

    private AuthResponse BuildAuthResponse(UserInfo user)
    {
        var token = _jwt.Generate(user);
        return new AuthResponse(token.Token, "Bearer", token.ExpiresAtUtc, ToProfile(user));
    }

    private static ProfileDto ToProfile(UserInfo user) =>
        new(user.Id, user.FullName, user.Email, user.MobileNumber, user.Roles, user.MustChangePassword, user.ProductUpdatesOptIn);
}
