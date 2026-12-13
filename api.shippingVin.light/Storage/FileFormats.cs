namespace api.shippingVin.light.Storage;

/// <summary>
/// Détecte le format réel d'un fichier d'après ses premiers octets (signature), sans faire confiance
/// au nom ni au Content-Type envoyés. Un .exe renommé en .jpg est donc refusé. SVG refusé (peut contenir du script).
/// </summary>
public static class FileFormats
{
    public sealed record FileFormat(string ContentType, string Extension, bool IsImage);

    public static readonly FileFormat Jpeg = new("image/jpeg", ".jpg", true);
    public static readonly FileFormat Png = new("image/png", ".png", true);
    public static readonly FileFormat Webp = new("image/webp", ".webp", true);
    public static readonly FileFormat Pdf = new("application/pdf", ".pdf", false);

    public const int HeaderLength = 12;

    public static FileFormat? Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return Jpeg;
        }

        if (header.Length >= 8 && header[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return Png;
        }

        if (header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8))
        {
            return Webp;
        }

        if (header.Length >= 5 && header[..5].SequenceEqual("%PDF-"u8))
        {
            return Pdf;
        }

        return null;
    }

    public static string ContentTypeForExtension(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".jpg" => Jpeg.ContentType,
        ".png" => Png.ContentType,
        ".webp" => Webp.ContentType,
        ".pdf" => Pdf.ContentType,
        _ => "application/octet-stream"
    };
}
