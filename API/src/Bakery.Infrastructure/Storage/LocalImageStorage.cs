using Bakery.Application.Abstractions;
using Bakery.Application.Options;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bakery.Infrastructure.Storage;

/// <summary>Stores uploads on local disk under a server-generated name. Swap for blob storage in production if needed.</summary>
internal sealed class LocalImageStorage : IImageStorage
{
    private readonly string _root;
    private readonly string _publicBase;

    public LocalImageStorage(IOptions<ImageUploadOptions> options, IHostEnvironment env)
    {
        var configured = options.Value.StorageRoot;
        _root = Path.GetFullPath(Path.IsPathRooted(configured) ? configured : Path.Combine(env.ContentRootPath, configured));
        _publicBase = options.Value.PublicBasePath.TrimEnd('/');
        Directory.CreateDirectory(_root);
    }

    public async Task<string> SaveAsync(byte[] content, string extension, CancellationToken ct)
    {
        var fileName = $"{Guid.NewGuid():N}{extension}";
        await File.WriteAllBytesAsync(Path.Combine(_root, fileName), content, ct);
        return fileName;
    }

    public Task DeleteAsync(string storagePath, CancellationToken ct)
    {
        // Only plain file names we generated are accepted; anything else is ignored.
        if (storagePath == Path.GetFileName(storagePath))
        {
            var path = Path.Combine(_root, storagePath);
            if (File.Exists(path)) File.Delete(path);
        }

        return Task.CompletedTask;
    }

    public string GetPublicUrl(string storagePath) => $"{_publicBase}/{Uri.EscapeDataString(storagePath)}";
}
