using Bakery.Domain.Entities;
using Bakery.Infrastructure.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bakery.Infrastructure.Persistence.Configurations;

internal sealed class ApplicationSettingConfiguration : IEntityTypeConfiguration<ApplicationSetting>
{
    public void Configure(EntityTypeBuilder<ApplicationSetting> builder)
    {
        builder.Property(s => s.SettingKey).HasMaxLength(100).IsRequired();
        builder.Property(s => s.SettingValue).HasMaxLength(500).IsRequired();
        builder.HasIndex(s => s.SettingKey).IsUnique();
    }
}

internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(u => u.FullName).HasMaxLength(100).IsRequired();
        builder.Property(u => u.PhoneNumber).HasMaxLength(15);

        // Identity does not enforce unique phone numbers; the database does.
        builder.HasIndex(u => u.PhoneNumber).IsUnique().HasFilter("[PhoneNumber] IS NOT NULL");
    }
}

internal sealed class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.Property(c => c.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(c => c.Name).IsUnique();

        builder.HasData(
            new Category { Id = 1, Name = "Butter Biscuits" },
            new Category { Id = 2, Name = "Half Moon Biscuits" },
            new Category { Id = 3, Name = "Cupcakes" },
            new Category { Id = 4, Name = "Oats Biscuits" },
            new Category { Id = 5, Name = "Chocolate Biscuits" });
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Products_Price_NonNegative", "[Price] >= 0");
            t.HasCheckConstraint("CK_Products_Quantity_NonNegative", "[AvailableQuantity] >= 0");
        });

        builder.Property(p => p.Name).HasMaxLength(Product.MaxNameLength).IsRequired();
        // No max length on purpose: SQL Server maps an unbounded string to nvarchar(max), so long descriptions are never truncated.
        builder.Property(p => p.Description);
        builder.Property(p => p.Unit).HasMaxLength(Product.MaxUnitLength).IsRequired();
        builder.Property(p => p.Price).HasPrecision(18, 2);
        builder.Property(p => p.ConcurrencyStamp).IsConcurrencyToken();
        builder.Ignore(p => p.IsPurchasable);

        builder.HasOne(p => p.Category).WithMany(c => c.Products).HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(p => p.Ingredients).WithOne().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(p => p.Images).WithOne().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(p => p.CustomisationGroups).WithOne().HasForeignKey(g => g.ProductId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(p => p.CategoryId);
        builder.HasIndex(p => new { p.IsDeleted, p.IsAvailable });
        builder.HasIndex(p => p.Name);
    }
}

internal sealed class ProductIngredientConfiguration : IEntityTypeConfiguration<ProductIngredient>
{
    public void Configure(EntityTypeBuilder<ProductIngredient> builder)
    {
        builder.Property(i => i.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(i => i.ProductId);
    }
}

internal sealed class ProductImageConfiguration : IEntityTypeConfiguration<ProductImage>
{
    public void Configure(EntityTypeBuilder<ProductImage> builder)
    {
        builder.Property(i => i.StoragePath).HasMaxLength(260).IsRequired();
        builder.Property(i => i.ContentType).HasMaxLength(50).IsRequired();
        builder.HasIndex(i => i.ProductId);
    }
}

internal sealed class CustomisationGroupConfiguration : IEntityTypeConfiguration<CustomisationGroup>
{
    public void Configure(EntityTypeBuilder<CustomisationGroup> builder)
    {
        builder.Property(g => g.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(g => new { g.ProductId, g.Name }).IsUnique();
        builder.HasMany(g => g.Options).WithOne(o => o.Group).HasForeignKey(o => o.GroupId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CustomisationOptionConfiguration : IEntityTypeConfiguration<CustomisationOption>
{
    public void Configure(EntityTypeBuilder<CustomisationOption> builder)
    {
        builder.Property(o => o.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(o => new { o.GroupId, o.Name }).IsUnique();
    }
}

internal sealed class CartConfiguration : IEntityTypeConfiguration<Cart>
{
    public void Configure(EntityTypeBuilder<Cart> builder)
    {
        builder.HasIndex(c => c.CustomerId).IsUnique();
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(c => c.Items).WithOne().HasForeignKey(i => i.CartId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CartItemConfiguration : IEntityTypeConfiguration<CartItem>
{
    public void Configure(EntityTypeBuilder<CartItem> builder)
    {
        builder.Property(i => i.SelectedOptionIds).HasMaxLength(200).IsRequired();
        builder.Property(i => i.SpecialInstructions).HasMaxLength(500);
        builder.Ignore(i => i.OptionIds);
        builder.HasOne(i => i.Product).WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => i.CartId);
        builder.HasIndex(i => i.ProductId);
    }
}

internal sealed class CustomerAddressConfiguration : IEntityTypeConfiguration<CustomerAddress>
{
    public void Configure(EntityTypeBuilder<CustomerAddress> builder)
    {
        builder.Property(a => a.AddressLine1).HasMaxLength(200).IsRequired();
        builder.Property(a => a.AddressLine2).HasMaxLength(200);
        builder.Property(a => a.City).HasMaxLength(100).IsRequired();
        builder.Property(a => a.State).HasMaxLength(100).IsRequired();
        builder.Property(a => a.Pincode).HasMaxLength(6).IsRequired();
        builder.Property(a => a.Landmark).HasMaxLength(200);
        builder.Property(a => a.AddressType).HasConversion<string>().HasMaxLength(20);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => new { a.CustomerId, a.IsDefault });

        // At most one default address per customer.
        builder.HasIndex(a => a.CustomerId).IsUnique().HasFilter("[IsDefault] = 1").HasDatabaseName("UX_CustomerAddresses_Default");
    }
}

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.Property(o => o.OrderNumber).HasMaxLength(30).IsRequired();
        builder.Property(o => o.CustomerNameSnapshot).HasMaxLength(100).IsRequired();
        builder.Property(o => o.CustomerEmailSnapshot).HasMaxLength(256).IsRequired();
        builder.Property(o => o.CustomerMobileSnapshot).HasMaxLength(15).IsRequired();
        builder.Property(o => o.DeliveryAddressSnapshot).HasMaxLength(1000).IsRequired();
        builder.Property(o => o.SubTotal).HasPrecision(18, 2);
        builder.Property(o => o.DeliveryCharge).HasPrecision(18, 2);
        builder.Property(o => o.TotalAmount).HasPrecision(18, 2);
        builder.Property(o => o.OrderStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.PaymentMethod).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.PaymentStatus).HasConversion<string>().HasMaxLength(20);
        builder.Ignore(o => o.NextAllowedStatuses);
        builder.Property(o => o.ConcurrencyStamp).IsConcurrencyToken();

        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(o => o.Items).WithOne().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => o.OrderNumber).IsUnique();
        builder.HasIndex(o => new { o.CustomerId, o.OrderDate });
        builder.HasIndex(o => new { o.OrderStatus, o.OrderDate });
        builder.HasIndex(o => o.OrderDate);
    }
}

internal sealed class OrderItemConfiguration : IEntityTypeConfiguration<OrderItem>
{
    public void Configure(EntityTypeBuilder<OrderItem> builder)
    {
        builder.Property(i => i.ProductNameSnapshot).HasMaxLength(150).IsRequired();
        builder.Property(i => i.UnitPriceSnapshot).HasPrecision(18, 2);
        builder.Property(i => i.LineTotal).HasPrecision(18, 2);
        builder.Property(i => i.IngredientsSnapshot).HasMaxLength(2000).IsRequired();
        builder.Property(i => i.CustomisationDetails).HasMaxLength(2000).IsRequired();
        builder.Property(i => i.SpecialInstructions).HasMaxLength(500);

        builder.HasOne<Product>().WithMany().HasForeignKey(i => i.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => i.OrderId);
        builder.HasIndex(i => i.ProductId);
    }
}

internal sealed class EmailNotificationConfiguration : IEntityTypeConfiguration<EmailNotification>
{
    public void Configure(EntityTypeBuilder<EmailNotification> builder)
    {
        builder.Property(m => m.NotificationType).HasConversion<string>().HasMaxLength(50);
        builder.Property(m => m.RecipientType).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.RecipientEmail).HasMaxLength(256).IsRequired();
        builder.Property(m => m.Subject).HasMaxLength(300).IsRequired();
        builder.Property(m => m.Body).IsRequired();
        builder.Property(m => m.DeduplicationKey).HasMaxLength(200).IsRequired();
        builder.Property(m => m.ErrorMessage).HasMaxLength(1000);

        builder.HasOne<Order>().WithMany().HasForeignKey(m => m.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => m.DeduplicationKey).IsUnique();
        builder.HasIndex(m => new { m.Status, m.NextAttemptAt });
        builder.HasIndex(m => m.OrderId);
    }
}

internal sealed class OrderStatusHistoryConfiguration : IEntityTypeConfiguration<OrderStatusHistory>
{
    public void Configure(EntityTypeBuilder<OrderStatusHistory> builder)
    {
        builder.Property(h => h.PreviousStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(h => h.NewStatus).HasConversion<string>().HasMaxLength(20);
        builder.Property(h => h.ChangedBy).HasMaxLength(256).IsRequired();
        builder.Property(h => h.Remarks).HasMaxLength(1000);

        builder.HasOne<Order>().WithMany(o => o.StatusHistory).HasForeignKey(h => h.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(h => new { h.OrderId, h.ChangedAt });
    }
}

internal sealed class OrderChangeRequestConfiguration : IEntityTypeConfiguration<OrderChangeRequest>
{
    public void Configure(EntityTypeBuilder<OrderChangeRequest> builder)
    {
        builder.Property(r => r.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Reason).HasMaxLength(1000).IsRequired();
        builder.Property(r => r.RequestedChanges).HasMaxLength(1000);
        builder.Property(r => r.DecidedBy).HasMaxLength(256);
        builder.Property(r => r.AdminRemarks).HasMaxLength(500);

        builder.HasOne<Order>().WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => r.OrderId);

        // At most one open request of each type per order: a double-click or retry cannot create a duplicate.
        builder.HasIndex(r => new { r.OrderId, r.Type }).IsUnique()
            .HasFilter("[Status] = 'Pending'").HasDatabaseName("UX_OrderChangeRequests_Pending");
    }
}

internal sealed class RevokedTokenConfiguration : IEntityTypeConfiguration<RevokedToken>
{
    public void Configure(EntityTypeBuilder<RevokedToken> builder)
    {
        builder.HasKey(t => t.TokenId);
        builder.Property(t => t.TokenId).HasMaxLength(64);
        builder.HasIndex(t => t.ExpiresAt);
    }
}
