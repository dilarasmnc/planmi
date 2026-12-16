using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Options;
using PlanMi.Application.Abstractions;

namespace PlanMi.Infrastructure.Storage;

public sealed class StorageOptions
{
    public string Provider { get; set; } = "LocalDisk";
    public LocalDiskOptions LocalDisk { get; set; } = new();
    public AzureBlobOptions AzureBlob { get; set; } = new();

    public sealed class LocalDiskOptions
    {
        public string RootPath { get; set; } = "./uploads";
        public string PublicBaseUrl { get; set; } = "http://localhost:5080/files";
    }

    public sealed class AzureBlobOptions
    {
        public string? ConnectionString { get; set; }
        public string Container { get; set; } = "planmi-public";
    }
}

/// <summary>Lokal disk — geliştirme veya tek sunuculu (VPS) kurulumlar için. API /files altında sunar.</summary>
public sealed class LocalDiskFileStorage(IOptions<StorageOptions> options) : IFileStorage
{
    private string Root => Path.GetFullPath(options.Value.LocalDisk.RootPath);

    public async Task<string> SaveAsync(string path, Stream content, string contentType, CancellationToken ct = default)
    {
        var full = SafePath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await using var fs = File.Create(full);
        await content.CopyToAsync(fs, ct);
        return $"{options.Value.LocalDisk.PublicBaseUrl.TrimEnd('/')}/{path.TrimStart('/')}";
    }

    public Task DeleteAsync(string path, CancellationToken ct = default)
    {
        var full = SafePath(path);
        if (File.Exists(full)) File.Delete(full);
        return Task.CompletedTask;
    }

    private string SafePath(string path)
    {
        var full = Path.GetFullPath(Path.Combine(Root, path.TrimStart('/')));
        if (!full.StartsWith(Root, StringComparison.Ordinal)) throw new InvalidOperationException("Invalid path");
        return full;
    }
}

/// <summary>Azure Blob Storage. Azure'a özel kod yalnızca burada.</summary>
public sealed class AzureBlobFileStorage : IFileStorage
{
    private readonly BlobContainerClient _container;

    public AzureBlobFileStorage(IOptions<StorageOptions> options)
    {
        var o = options.Value.AzureBlob;
        _container = new BlobContainerClient(o.ConnectionString, o.Container);
    }

    public async Task<string> SaveAsync(string path, Stream content, string contentType, CancellationToken ct = default)
    {
        await _container.CreateIfNotExistsAsync(PublicAccessType.Blob, cancellationToken: ct);
        var blob = _container.GetBlobClient(path.TrimStart('/'));
        await blob.UploadAsync(content, new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } }, ct);
        return blob.Uri.ToString();
    }

    public Task DeleteAsync(string path, CancellationToken ct = default)
        => _container.GetBlobClient(path.TrimStart('/')).DeleteIfExistsAsync(cancellationToken: ct);
}
