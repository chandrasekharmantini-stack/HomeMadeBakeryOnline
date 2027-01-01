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
        var adminOptions = sp.GetRequiredService<IOptions<AdminSeedOptions>>().Value;
        var adminEmail = await EnsureAdminEmailSettingAsync(db, adminOptions, cancellationToken);
        await SeedAdminAsync(
            sp.GetRequiredService<UserManager<ApplicationUser>>(),
            sp.GetRequiredService<IPasswordHasher<ApplicationUser>>(),
            adminOptions,
            adminEmail);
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

    private async Task<string?> EnsureAdminEmailSettingAsync(AppDbContext db, AdminSeedOptions options, CancellationToken ct)
    {
        var setting = await db.ApplicationSettings
            .SingleOrDefaultAsync(s => s.SettingKey == AdminConfigurationService.AdminEmailKey, ct);
        if (setting is not null)
        {
            if (!setting.IsActive)
            {
                _logger.LogWarning("Admin seeding skipped: the database AdminEmail setting is inactive");
                return null;
            }

            return EmailNormalizer.Normalize(setting.SettingValue);
        }

        if (string.IsNullOrWhiteSpace(options.Email))
        {
            _logger.LogWarning("Admin email setting not created: AdminSeed:Email is not configured");
            return null;
        }

        var email = EmailNormalizer.Normalize(options.Email);
        db.ApplicationSettings.Add(ApplicationSetting.Create(
            AdminConfigurationService.AdminEmailKey, email, DateTime.UtcNow));
        await db.SaveChangesAsync(ct);
        _logger.LogInformation("Initialized the active admin email in ApplicationSettings");
        return email;
    }

    private async Task SeedAdminAsync(
        UserManager<ApplicationUser> users,
        IPasswordHasher<ApplicationUser> hasher,
        AdminSeedOptions options,
        string? configuredEmail)
    {
        if (string.IsNullOrWhiteSpace(configuredEmail))
        {
            _logger.LogWarning("Admin seeding skipped: no active admin email is configured in the database");
            return;
        }

        var email = EmailNormalizer.Normalize(configuredEmail);
        var admin = await users.FindByEmailAsync(email);
        if (admin is not null && (!admin.IsActive || !await users.IsInRoleAsync(admin, Roles.Admin)))
        {
            _logger.LogError("Admin seeding skipped: the configured email belongs to an account that is not already an active Admin");
            return;
        }

        if (admin is null)
        {
            if (string.IsNullOrWhiteSpace(options.Password))
            {
                _logger.LogWarning("Admin account not created: AdminSeed:Password is not configured (use user-secrets or an environment variable)");
                return;
            }

            IndianMobile.TryNormalize(options.MobileNumber, out var mobile);
            admin = new ApplicationUser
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

            var role = await users.AddToRoleAsync(admin, Roles.Admin);
            if (!role.Succeeded)
            {
                _logger.LogError("Admin seeding failed: the Admin role could not be assigned");
                return;
            }

            _logger.LogWarning("Initial admin account created for {Email}. The initial password MUST be changed before use", email);
        }

        foreach (var other in (await users.GetUsersInRoleAsync(Roles.Admin)).Where(u => u.Id != admin.Id).ToList())
        {
            await users.RemoveFromRoleAsync(other, Roles.Admin);
            _logger.LogWarning("Removed the Admin role from unexpected account {UserId}; only the database-configured admin may hold it", other.Id);
        }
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
