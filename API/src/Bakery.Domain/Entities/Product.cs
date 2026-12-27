using Bakery.Domain.Common;

namespace Bakery.Domain.Entities;

public class Product
{
    public const int MaxNameLength = 150;
    // Not a storage limit (the column is nvarchar(max)); requests above this are rejected with a 400, never truncated.
    public const int MaxDescriptionLength = 20000;
    public const int MaxUnitLength = 30;

    private Product()
    {
    }

    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public int CategoryId { get; private set; }
    public Category? Category { get; private set; }
    public decimal Price { get; private set; }
    public int AvailableQuantity { get; private set; }
    public string Unit { get; private set; } = string.Empty;
    public bool IsAvailable { get; private set; }
    public bool AllowSpecialInstructions { get; private set; }
    public bool IsDeleted { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    /// <summary>Application-managed optimistic concurrency token for admin edits.</summary>
    public Guid ConcurrencyStamp { get; private set; } = Guid.NewGuid();

    public List<ProductIngredient> Ingredients { get; private set; } = new();
    public List<ProductImage> Images { get; private set; } = new();
    public List<CustomisationGroup> CustomisationGroups { get; private set; } = new();

    /// <summary>True when the product can currently be sold.</summary>
    public bool IsPurchasable => !IsDeleted && IsAvailable && AvailableQuantity > 0;

    public static Product Create(
        string name,
        string? description,
        int categoryId,
        decimal price,
        int availableQuantity,
        string unit,
        bool isAvailable,
        bool allowSpecialInstructions,
        DateTime utcNow)
    {
        var product = new Product { CreatedAt = utcNow };
        product.Apply(name, description, categoryId, price, availableQuantity, unit, isAvailable, allowSpecialInstructions, utcNow);
        return product;
    }

    public void Update(
        string name,
        string? description,
        int categoryId,
        decimal price,
        int availableQuantity,
        string unit,
        bool isAvailable,
        bool allowSpecialInstructions,
        DateTime utcNow) =>
        Apply(name, description, categoryId, price, availableQuantity, unit, isAvailable, allowSpecialInstructions, utcNow);

    public void ReplaceIngredients(IEnumerable<string> names, DateTime utcNow)
    {
        var cleaned = names
            .Select(n => n?.Trim() ?? string.Empty)
            .Where(n => n.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        Ingredients.Clear();
        var order = 0;
        foreach (var name in cleaned)
        {
            Ingredients.Add(new ProductIngredient { Name = name, SortOrder = order++ });
        }

        Touch(utcNow);
    }

    public void MarkDeleted(DateTime utcNow)
    {
        IsDeleted = true;
        IsAvailable = false;
        Touch(utcNow);
    }

    public void Touch(DateTime utcNow)
    {
        UpdatedAt = utcNow;
        ConcurrencyStamp = Guid.NewGuid();
    }

    private void Apply(
        string name,
        string? description,
        int categoryId,
        decimal price,
        int availableQuantity,
        string unit,
        bool isAvailable,
        bool allowSpecialInstructions,
        DateTime utcNow)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Product name is required.");
        if (price < 0) throw new DomainException("Product price cannot be negative.");
        if (availableQuantity < 0) throw new DomainException("Available quantity cannot be negative.");
        if (string.IsNullOrWhiteSpace(unit)) throw new DomainException("Product unit is required.");

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        CategoryId = categoryId;
        Price = decimal.Round(price, 2, MidpointRounding.AwayFromZero);
        AvailableQuantity = availableQuantity;
        Unit = unit.Trim();
        IsAvailable = isAvailable;
        AllowSpecialInstructions = allowSpecialInstructions;
        Touch(utcNow);
    }
}
