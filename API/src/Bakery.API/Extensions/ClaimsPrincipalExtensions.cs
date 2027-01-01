using System.Security.Claims;

namespace Bakery.API.Extensions;

public static class ClaimsPrincipalExtensions
{
    public static Guid GetUserId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue("sub") ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id)
            ? id
            : throw new UnauthorizedAccessException("Authenticated token does not carry a valid user id.");
    }

    public static string? GetTokenId(this ClaimsPrincipal user) => user.FindFirstValue("jti");

    /// <summary>The authenticated user's email from the validated JWT; never taken from a request body.</summary>
    public static string GetEmail(this ClaimsPrincipal user) =>
        user.FindFirstValue("email") ?? user.FindFirstValue(ClaimTypes.Email)
        ?? throw new UnauthorizedAccessException("Authenticated token does not carry an email.");

    public static DateTime GetTokenExpiryUtc(this ClaimsPrincipal user) =>
        long.TryParse(user.FindFirstValue("exp"), out var exp)
            ? DateTimeOffset.FromUnixTimeSeconds(exp).UtcDateTime
            : DateTime.UtcNow.AddHours(1);
}
