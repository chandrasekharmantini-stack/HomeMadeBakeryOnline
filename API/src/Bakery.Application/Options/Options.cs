namespace Bakery.Application.Options;

public sealed class DeliveryOptions
{
    public const string SectionName = "Delivery";

    /// <summary>Charge applied when the subtotal is below the free-delivery threshold.</summary>
    public decimal FlatCharge { get; set; } = 40m;

    /// <summary>Subtotal at or above which delivery is free. Zero disables free delivery.</summary>
    public decimal FreeDeliveryThreshold { get; set; } = 500m;
}

public sealed class ImageUploadOptions
{
    public const string SectionName = "ImageUpload";

    public long MaxFileSizeBytes { get; set; } = 2 * 1024 * 1024;
    public int MaxImagesPerProduct { get; set; } = 5;
    public string StorageRoot { get; set; } = "uploads";
    public string PublicBasePath { get; set; } = "/uploads";
}

public sealed class NotificationOptions
{
    public const string SectionName = "Notifications";

    /// <summary>The only recipient of admin notifications (new orders, customer requests).</summary>
    public string AdminEmail { get; set; } = string.Empty;

    /// <summary>Base URL of the web app, used to build password reset links.</summary>
    public string FrontendBaseUrl { get; set; } = "http://localhost:4200";
    public string BusinessName { get; set; } = "Homemade Bakery";

    /// <summary>Shown in the email footer. Falls back to <see cref="AdminEmail"/> when empty.</summary>
    public string ContactEmail { get; set; } = string.Empty;
    public string ContactPhone { get; set; } = string.Empty;

    /// <summary>Public base URL of this API (e.g. https://api.example.com). Needed to show product images in emails.</summary>
    public string PublicApiBaseUrl { get; set; } = string.Empty;

    /// <summary>Time zone used to display dates in emails (IANA or Windows id). Falls back to UTC if it cannot be resolved.</summary>
    public string TimeZoneId { get; set; } = "Asia/Kolkata";
    public string TimeZoneLabel { get; set; } = "IST";

    public ProductEmailOptions ProductEvents { get; set; } = new();
}

/// <summary>Which product changes email customers who opted in to product updates.</summary>
public sealed class ProductEmailOptions
{
    public bool Enabled { get; set; } = true;
    public bool ProductCreated { get; set; } = true;
    public bool PriceChanged { get; set; } = true;
    public bool AvailabilityChanged { get; set; } = true;

    /// <summary>Stock level edits are frequent and noisy, so they are off by default.</summary>
    public bool StockUpdated { get; set; }
}
