namespace PlanMi.Application.Abstractions;

/// <summary>Logo, hekim fotoğrafı, galeri vb. herkese açık dosyalar. Azure Blob / S3 / lokal disk.</summary>
public interface IFileStorage
{
    /// <returns>Dosyanın herkese açık URL'i.</returns>
    Task<string> SaveAsync(string path, Stream content, string contentType, CancellationToken ct = default);
    Task DeleteAsync(string path, CancellationToken ct = default);
}
