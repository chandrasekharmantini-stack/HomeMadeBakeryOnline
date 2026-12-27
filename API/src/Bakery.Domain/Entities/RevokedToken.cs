namespace Bakery.Domain.Entities;

/// <summary>A JWT id that was logged out before its natural expiry.</summary>
public class RevokedToken
{
    public string TokenId { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}
