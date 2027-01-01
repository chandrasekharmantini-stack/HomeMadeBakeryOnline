using Bakery.Application.Common;
using Bakery.Application.Abstractions;
using Bakery.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Bakery.API.Extensions;

public static class Policies
{
    public const string AdminOnly = "AdminOnly";
}

public sealed class AdminRequirement : IAuthorizationRequirement
{
}

/// <summary>
/// Admin functionality is limited to the active database-configured admin account and requires a changed initial password.
/// </summary>
public sealed class AdminAuthorizationHandler : AuthorizationHandler<AdminRequirement>
{
    private readonly IAdminConfigurationService _adminConfiguration;

    public AdminAuthorizationHandler(IAdminConfigurationService adminConfiguration) =>
        _adminConfiguration = adminConfiguration;

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminRequirement requirement)
    {
        var user = context.User;
        var email = user.FindFirst("email")?.Value;
        var adminEmail = await _adminConfiguration.GetAdminEmailAsync(context.Resource switch
        {
            HttpContext httpContext => httpContext.RequestAborted,
            AuthorizationFilterContext filterContext => filterContext.HttpContext.RequestAborted,
            _ => CancellationToken.None
        });

        if (!user.IsInRole(Roles.Admin) || string.IsNullOrWhiteSpace(adminEmail) ||
            !string.Equals(EmailNormalizer.Normalize(email ?? string.Empty),
                EmailNormalizer.Normalize(adminEmail), StringComparison.Ordinal))
        {
            return;
        }

        if (user.FindFirst(JwtClaims.PasswordChange)?.Value == "true")
        {
            context.Fail(new AuthorizationFailureReason(this, "The initial admin password must be changed first."));
            return;
        }

        context.Succeed(requirement);
    }
}

public static class JwtClaims
{
    public const string PasswordChange = "pwd_change";
}
