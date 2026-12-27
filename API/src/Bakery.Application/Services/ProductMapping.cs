using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Domain.Entities;

namespace Bakery.Application.Services;

public static class ProductMapping
{
    /// <summary>Maps a product. Non-admin callers only see active customisation options.</summary>
    public static ProductDto ToDto(Product p, IImageStorage storage, bool isAdmin) =>
        new(p.Id,
            p.Name,
            p.Description,
            p.CategoryId,
            p.Category?.Name ?? string.Empty,
            p.Price,
            p.AvailableQuantity,
            p.Unit,
            p.IsAvailable,
            p.IsPurchasable,
            p.AllowSpecialInstructions,
            p.Ingredients.OrderBy(i => i.SortOrder).Select(i => i.Name).ToList(),
            p.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder)
                .Select(i => new ProductImageDto(i.Id, storage.GetPublicUrl(i.StoragePath), i.IsPrimary)).ToList(),
            p.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder)
                .Select(i => storage.GetPublicUrl(i.StoragePath)).FirstOrDefault(),
            ToGroupDtos(p.CustomisationGroups, isAdmin),
            p.CreatedAt,
            p.UpdatedAt);

    public static ProductListItemDto ToListItem(Product p, IImageStorage storage)
    {
        var image = p.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.SortOrder).FirstOrDefault();
        return new ProductListItemDto(
            p.Id, p.Name, p.Description, p.CategoryId, p.Category?.Name ?? string.Empty, p.Price, p.AvailableQuantity, p.Unit,
            p.IsAvailable, p.IsPurchasable, image is null ? null : storage.GetPublicUrl(image.StoragePath));
    }

    public static IReadOnlyList<CustomisationGroupDto> ToGroupDtos(IEnumerable<CustomisationGroup> groups, bool isAdmin) =>
        groups
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Id)
            .Select(g => ToGroupDto(g, isAdmin))
            .Where(g => isAdmin || g.Options.Count > 0)
            .ToList();

    public static CustomisationGroupDto ToGroupDto(CustomisationGroup g, bool isAdmin) =>
        new(g.Id, g.Name, g.IsRequired, g.SortOrder,
            g.Options
                .Where(o => isAdmin || o.IsActive)
                .OrderBy(o => o.SortOrder).ThenBy(o => o.Id)
                .Select(o => new CustomisationOptionDto(o.Id, o.Name, o.SortOrder, o.IsActive))
                .ToList());
}

public static class ImageSignature
{
    public static readonly IReadOnlyDictionary<string, string> AllowedContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = ".jpg",
            ["image/png"] = ".png",
            ["image/webp"] = ".webp"
        };

    /// <summary>Detects the real image type from the file's magic bytes. File name and extension are never consulted.</summary>
    public static string? DetectContentType(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            return "image/jpeg";

        ReadOnlySpan<byte> png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        if (data.Length >= 8 && data[..8].SequenceEqual(png))
            return "image/png";

        // RIFF....WEBP
        if (data.Length >= 12 &&
            data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' &&
            data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P')
            return "image/webp";

        return null;
    }
}
