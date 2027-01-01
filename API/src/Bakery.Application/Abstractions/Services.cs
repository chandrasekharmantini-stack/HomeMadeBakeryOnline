namespace Bakery.Application.Abstractions;

public interface IEmailService
{
    /// <summary>Sends one HTML email. Throws on failure so the caller (the email queue) can retry.</summary>
    Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken ct);
}

public interface IImageStorage
{
    /// <summary>Persists validated image bytes under a server-generated name and returns the storage reference.</summary>
    Task<string> SaveAsync(byte[] content, string extension, CancellationToken ct);
    Task DeleteAsync(string storagePath, CancellationToken ct);

    /// <summary>Maps a storage reference to the URL the client uses to fetch the image.</summary>
    string GetPublicUrl(string storagePath);
}
