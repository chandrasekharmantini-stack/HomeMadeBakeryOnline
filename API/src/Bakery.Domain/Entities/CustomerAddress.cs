using System.Text.Json;
using Bakery.Domain.Enums;

namespace Bakery.Domain.Entities;

public class CustomerAddress
{
    public int Id { get; set; }
    public Guid CustomerId { get; set; }
    public string AddressLine1 { get; set; } = string.Empty;
    public string? AddressLine2 { get; set; }
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string Pincode { get; set; } = string.Empty;
    public string? Landmark { get; set; }
    public AddressType AddressType { get; set; }
    public bool IsDefault { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public AddressSnapshot ToSnapshot() =>
        new(AddressLine1, AddressLine2, City, State, Pincode, Landmark, AddressType.ToString());
}

/// <summary>Immutable copy of a delivery address stored with every order.</summary>
public sealed record AddressSnapshot(
    string AddressLine1,
    string? AddressLine2,
    string City,
    string State,
    string Pincode,
    string? Landmark,
    string AddressType)
{
    public string Serialize() => JsonSerializer.Serialize(this);

    public static AddressSnapshot? Deserialize(string json) =>
        string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<AddressSnapshot>(json);

    public string ToDisplayString()
    {
        var parts = new List<string> { AddressLine1 };
        if (!string.IsNullOrWhiteSpace(AddressLine2)) parts.Add(AddressLine2!);
        if (!string.IsNullOrWhiteSpace(Landmark)) parts.Add($"Landmark: {Landmark}");
        parts.Add($"{City}, {State} - {Pincode}");
        return string.Join(", ", parts);
    }
}
