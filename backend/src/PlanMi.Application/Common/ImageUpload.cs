namespace PlanMi.Application.Common;

/// <summary>
/// Yüklenen görselin doğrulanması. İstemcinin bildirdiği Content-Type'a güvenilmez: içerik imzası (magic bytes)
/// okunur; yalnızca JPEG, PNG ve WebP kabul edilir. SVG (betik içerebilir) ve diğer türler reddedilir.
/// </summary>
public static class ImageUpload
{
    public const long MaxBytes = 2 * 1024 * 1024;

    public sealed record Checked(byte[] Bytes, string ContentType, string Extension);

    public static async Task<Checked> ReadAsync(Stream content, long declaredLength, CancellationToken ct)
    {
        if (declaredLength is <= 0 or > MaxBytes) throw new ValidationAppException("file.tooLarge");
        using var ms = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(buffer, ct)) > 0)
        {
            ms.Write(buffer, 0, read);
            if (ms.Length > MaxBytes) throw new ValidationAppException("file.tooLarge");
        }
        var bytes = ms.ToArray();
        var (type, ext) = Sniff(bytes) ?? throw new ValidationAppException("file.invalidType");
        return new Checked(bytes, type, ext);
    }

    public static (string ContentType, string Extension)? Sniff(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ("image/jpeg", "jpg");
        if (b.Length >= 8 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return ("image/png", "png");
        if (b.Length >= 12 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8)) return ("image/webp", "webp");
        return null;
    }
}
