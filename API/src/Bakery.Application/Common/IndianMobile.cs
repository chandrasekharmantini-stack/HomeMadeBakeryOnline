using System.Text.RegularExpressions;

namespace Bakery.Application.Common;

public static partial class IndianMobile
{
    // Accepts 9876543210, 09876543210, 919876543210, +919876543210 (spaces and dashes ignored).
    [GeneratedRegex(@"^(?:\+?91|0)?([6-9]\d{9})$")]
    private static partial Regex Pattern();

    /// <summary>Normalises an Indian mobile number to its 10-digit national form.</summary>
    public static bool TryNormalize(string? input, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(input)) return false;

        var compact = input.Replace(" ", string.Empty).Replace("-", string.Empty);
        var match = Pattern().Match(compact);
        if (!match.Success) return false;

        normalized = match.Groups[1].Value;
        return true;
    }
}

public static class EmailNormalizer
{
    public static string Normalize(string email) => email.Trim().ToLowerInvariant();
}
