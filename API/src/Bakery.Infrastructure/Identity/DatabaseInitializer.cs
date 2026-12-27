using Bakery.Application.Common;
using Bakery.Domain.Entities;
using Bakery.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bakery.Infrastructure.Identity;

/// <summary>Applies the schema, seeds the two roles, the single Admin account and the starter catalogue at startup.</summary>
internal sealed class DatabaseInitializer : IHostedService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(IServiceProvider services, ILogger<DatabaseInitializer> logger)
    {
        _services = services;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = _services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var dbOptions = sp.GetRequiredService<IOptions<DatabaseOptions>>().Value;

        switch (dbOptions.Initialization.ToLowerInvariant())
        {
            case "migrate":
                _logger.LogInformation("Applying database migrations");
                await db.Database.MigrateAsync(cancellationToken);
                break;
            case "ensurecreated":
                await db.Database.EnsureCreatedAsync(cancellationToken);
                break;
        }

        if (!dbOptions.SeedData)
        {
            return;
        }

        await SeedRolesAsync(sp.GetRequiredService<RoleManager<IdentityRole<Guid>>>());
        await SeedAdminAsync(
            sp.GetRequiredService<UserManager<ApplicationUser>>(),
            sp.GetRequiredService<IPasswordHasher<ApplicationUser>>(),
            sp.GetRequiredService<IOptions<AdminSeedOptions>>().Value);
        await SeedCatalogAsync(db, sp.GetRequiredService<IOptions<CatalogSeedOptions>>().Value, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // Exactly two roles exist: Admin and Customer.
    private static async Task SeedRolesAsync(RoleManager<IdentityRole<Guid>> roles)
    {
        foreach (var role in new[] { Roles.Admin, Roles.Customer })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                await roles.CreateAsync(new IdentityRole<Guid>(role));
            }
        }
    }

    private async Task SeedAdminAsync(UserManager<ApplicationUser> users, IPasswordHasher<ApplicationUser> hasher, AdminSeedOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Email))
        {
            _logger.LogWarning("Admin seeding skipped: AdminSeed:Email is not configured");
            return;
        }

        var email = EmailNormalizer.Normalize(options.Email);

        // There must be exactly one Admin. Anyone else holding the role loses it.
        foreach (var other in (await users.GetUsersInRoleAsync(Roles.Admin))
                     .Where(u => !string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            await users.RemoveFromRoleAsync(other, Roles.Admin);
            _logger.LogWarning("Removed the Admin role from unexpected account {UserId}; only the configured admin may hold it", other.Id);
        }

        var existing = await users.FindByEmailAsync(email);
        if (existing is not null)
        {
            // Never touch the password of an existing account; only guarantee the role.
            if (!await users.IsInRoleAsync(existing, Roles.Admin))
            {
                await users.AddToRoleAsync(existing, Roles.Admin);
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(options.Password))
        {
            _logger.LogWarning("Admin account not created: AdminSeed:Password is not configured (use user-secrets or an environment variable)");
            return;
        }

        IndianMobile.TryNormalize(options.MobileNumber, out var mobile);
        var admin = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = string.IsNullOrWhiteSpace(options.FullName) ? "Bakery Admin" : options.FullName.Trim(),
            PhoneNumber = string.IsNullOrEmpty(mobile) ? null : mobile,
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
            MustChangePassword = true
        };

        // The initial password is hashed with the Identity hasher but deliberately not run through the password policy:
        // it is a temporary credential that must be replaced (with a policy-compliant one) before admin APIs unlock.
        admin.PasswordHash = hasher.HashPassword(admin, options.Password);

        var result = await users.CreateAsync(admin);
        if (!result.Succeeded)
        {
            _logger.LogError("Admin seeding failed: {Errors}", string.Join("; ", result.Errors.Select(e => e.Code)));
            return;
        }

        await users.AddToRoleAsync(admin, Roles.Admin);
        _logger.LogWarning("Initial admin account created for {Email}. The initial password MUST be changed before use", email);
    }

    private async Task SeedCatalogAsync(AppDbContext db, CatalogSeedOptions options, CancellationToken ct)
    {
        // Only seeds a completely empty catalogue (soft-deleted rows count), so admin deletions are never undone.
        if (options.InitialProducts.Count == 0 || await db.Products.AnyAsync(ct))
        {
            return;
        }

        var categories = await db.Categories.ToListAsync(ct);
        var now = DateTime.UtcNow;
        foreach (var item in options.InitialProducts.Where(p => !string.IsNullOrWhiteSpace(p.Name)))
        {
            var category = categories.FirstOrDefault(c => c.Name.Equals(item.Category, StringComparison.OrdinalIgnoreCase));
            if (category is null)
            {
                _logger.LogWarning("Seed product '{Name}' skipped: unknown category '{Category}'", item.Name, item.Category);
                continue;
            }

            // Price and stock are never seeded: products start unavailable at 0 until the admin sets real values.
            db.Products.Add(Product.Create(
                item.Name.Trim(), item.Description, category.Id, price: 0m, availableQuantity: 0,
                string.IsNullOrWhiteSpace(item.Unit) ? "pack" : item.Unit, isAvailable: false, allowSpecialInstructions: true, now));
        }

        await db.SaveChangesAsync(ct);
        _logger.LogInformation("Starter catalogue created; the admin must set prices and stock before products can be sold");
    }
}
