namespace Bakery.Infrastructure.Identity;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "Bakery.API";
    public string Audience { get; set; } = "Bakery.Clients";

    /// <summary>HMAC signing key (min 32 chars). Supply via user-secrets or environment variables, never source control.</summary>
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 60;
}

public sealed class AdminSeedOptions
{
    public const string SectionName = "AdminSeed";

    public string FullName { get; set; } = "Bakery Admin";
    public string Email { get; set; } = string.Empty;
    public string MobileNumber { get; set; } = string.Empty;

    /// <summary>Supply via user-secrets or environment variables. Seeding is skipped when empty.</summary>
    public string Password { get; set; } = string.Empty;
}

public sealed class CatalogSeedOptions
{
    public const string SectionName = "Catalog";

    /// <summary>Starter products created once on an empty catalogue. Prices and stock are intentionally not part of the seed.</summary>
    public List<InitialProduct> InitialProducts { get; set; } = new();
}

public sealed class InitialProduct
{
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Unit { get; set; } = "pack";
    public string Description { get; set; } = string.Empty;
}

public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Migrate (apply EF migrations), EnsureCreated (tests/dev only) or None.</summary>
    public string Initialization { get; set; } = "None";

    /// <summary>Seeds the Admin/Customer roles and the initial Admin account (when configured).</summary>
    public bool SeedData { get; set; } = true;
}
