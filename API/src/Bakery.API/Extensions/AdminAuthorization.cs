using Bakery.Application.Common;
using Bakery.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Bakery.API.Extensions;

public static class Policies
{
    public const string AdminOnly = "AdminOnly";
}

public sealed class AdminRequirement : IAuthorizationRequirement
{
}

/// <summary>
/// Admin functionality is limited to the one configured admin account: the caller must hold the Admin role, must be the
/// configured admin email, and must no longer be using the initial (temporary) password.
/// </summary>
public sealed class AdminAuthorizationHandler : AuthorizationHandler<AdminRequirement>
{
    private readonly string _adminEmail;

    public AdminAuthorizationHandler(IOptions<AdminSeedOptions> options) =>
        _adminEmail = EmailNormalizer.Normalize(options.Value.Email ?? string.Empty);

    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminRequirement requirement)
    {
        var user = context.User;
        var email = user.FindFirst("email")?.Value;

        if (!user.IsInRole(Roles.Admin) || _adminEmail.Length == 0 ||
            !string.Equals(email, _adminEmail, StringComparison.OrdinalIgnoreCase))
        {
            return Task.CompletedTask;
        }

        if (user.FindFirst(JwtClaims.PasswordChange)?.Value == "true")
        {
            context.Fail(new AuthorizationFailureReason(this, "The initial admin password must be changed first."));
            return Task.CompletedTask;
        }

        context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

public static class JwtClaims
{
    public const string PasswordChange = "pwd_change";
}
