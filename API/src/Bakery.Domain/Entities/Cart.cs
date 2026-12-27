using Bakery.Domain.Common;

namespace Bakery.Domain.Entities;

public class Cart
{
    public int Id { get; set; }
    public Guid CustomerId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public List<CartItem> Items { get; set; } = new();

    /// <summary>Adds the line, or merges into an identical existing line (same product, options, instructions).</summary>
    public CartItem AddOrMerge(int productId, int quantity, IEnumerable<int> optionIds, string? specialInstructions, DateTime utcNow)
    {
        if (quantity <= 0) throw new DomainException("Quantity must be greater than zero.");

        var key = CartItem.BuildOptionKey(optionIds);
        var instructions = string.IsNullOrWhiteSpace(specialInstructions) ? null : specialInstructions.Trim();

        var existing = Items.FirstOrDefault(i =>
            i.ProductId == productId &&
            i.SelectedOptionIds == key &&
            string.Equals(i.SpecialInstructions, instructions, StringComparison.Ordinal));

        UpdatedAt = utcNow;
        if (existing is not null)
        {
            existing.Quantity += quantity;
            return existing;
        }

        var item = new CartItem
        {
            ProductId = productId,
            Quantity = quantity,
            SelectedOptionIds = key,
            SpecialInstructions = instructions
        };
        Items.Add(item);
        return item;
    }
}

public class CartItem
{
    public int Id { get; set; }
    public int CartId { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }

    /// <summary>Sorted, comma-separated customisation option ids.</summary>
    public string SelectedOptionIds { get; set; } = string.Empty;
    public string? SpecialInstructions { get; set; }

    public IReadOnlyList<int> OptionIds =>
        SelectedOptionIds.Length == 0
            ? Array.Empty<int>()
            : SelectedOptionIds.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();

    public static string BuildOptionKey(IEnumerable<int> optionIds) =>
        string.Join(',', optionIds.Distinct().OrderBy(i => i));
}
