namespace Bakery.Domain.Entities;

public class ProductIngredient
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
}

public class ProductImage
{
    public int Id { get; set; }
    public int ProductId { get; set; }

    /// <summary>Relative storage reference (never a client-supplied name).</summary>
    public string StoragePath { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public bool IsPrimary { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>A customer-selectable group of options for one product, e.g. "Sugar level".</summary>
public class CustomisationGroup
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsRequired { get; set; }
    public int SortOrder { get; set; }

    public List<CustomisationOption> Options { get; set; } = new();
}

public class CustomisationOption
{
    public int Id { get; set; }
    public int GroupId { get; set; }
    public CustomisationGroup? Group { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
}
