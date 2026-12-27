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

    /// <summary>Recipient of new-order notifications.</summary>
    public string AdminEmail { get; set; } = string.Empty;

    /// <summary>Base URL of the web app, used to build password reset links.</summary>
    public string FrontendBaseUrl { get; set; } = "http://localhost:4200";
    public string BusinessName { get; set; } = "Homemade Bakery";
}
