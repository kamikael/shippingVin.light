using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.Options;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace api.shippingVin.light.Storage;

/// <summary>
/// Contrôle et prépare un fichier envoyé :
/// - taille max, format réel détecté par signature (JPEG, PNG, WebP, PDF si autorisé) ;
/// - images : redressées selon l'EXIF, réduites à MaxImageWidth de large, métadonnées supprimées
///   (dont la position GPS des photos de téléphone), puis réencodées dans leur format d'origine.
/// </summary>
public sealed class UploadProcessor(IOptions<StorageOptions> options)
{
    public const string Field = "file";

    // Protection contre les « bombes » de décompression : une image minuscule sur disque mais énorme en mémoire.
    private const long MaxPixels = 50_000_000;

    private readonly StorageOptions _options = options.Value;

    public sealed record ProcessedFile(Stream Content, FileFormats.FileFormat Format);

    public async Task<ProcessedFile> ProcessAsync(IFormFile? file, bool allowPdf, CancellationToken cancellationToken)
    {
        var allowed = allowPdf ? "JPG, PNG, WebP ou PDF" : "JPG, PNG ou WebP";

        if (file is null || file.Length == 0)
        {
            throw Invalid("Aucun fichier reçu.");
        }

        if (file.Length > _options.MaxFileBytes)
        {
            throw Invalid($"Fichier trop volumineux ({file.Length / 1024d / 1024d:0.#} Mo) : {_options.MaxFileBytes / 1024 / 1024} Mo maximum.");
        }

        await using var input = file.OpenReadStream();

        var header = new byte[FileFormats.HeaderLength];
        var read = await input.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        var format = FileFormats.Detect(header.AsSpan(0, read));

        if (format is null || (format == FileFormats.Pdf && !allowPdf))
        {
            throw Invalid($"Type de fichier non accepté : envoyez un fichier {allowed}.");
        }

        input.Position = 0;

        if (!format.IsImage)
        {
            var copy = new MemoryStream();
            await input.CopyToAsync(copy, cancellationToken);
            copy.Position = 0;
            return new ProcessedFile(copy, format);
        }

        return new ProcessedFile(await ResizeAsync(input, format, cancellationToken), format);
    }

    private async Task<Stream> ResizeAsync(Stream input, FileFormats.FileFormat format, CancellationToken cancellationToken)
    {
        Image image;
        try
        {
            var info = await Image.IdentifyAsync(input, cancellationToken);
            if ((long)info.Width * info.Height > MaxPixels)
            {
                throw Invalid("Image trop grande (dimensions). Envoyez une photo plus petite.");
            }

            input.Position = 0;
            image = await Image.LoadAsync(new DecoderOptions { MaxFrames = 1 }, input, cancellationToken);
        }
        catch (Exception ex) when (ex is ImageFormatException or UnknownImageFormatException or InvalidImageContentException)
        {
            throw Invalid("Image illisible ou corrompue.");
        }

        using (image)
        {
            image.Mutate(x => x.AutoOrient());

            if (image.Width > _options.MaxImageWidth)
            {
                image.Mutate(x => x.Resize(new ResizeOptions
                {
                    Mode = ResizeMode.Max,
                    Size = new Size(_options.MaxImageWidth, 0)
                }));
            }

            image.Metadata.ExifProfile = null;
            image.Metadata.IptcProfile = null;
            image.Metadata.XmpProfile = null;

            IImageEncoder encoder = format == FileFormats.Png ? new PngEncoder()
                : format == FileFormats.Webp ? new WebpEncoder { Quality = 80 }
                : new JpegEncoder { Quality = 82 };

            var output = new MemoryStream();
            await image.SaveAsync(output, encoder, cancellationToken);
            output.Position = 0;
            return output;
        }
    }

    private static ValidationException Invalid(string message) => new([new ValidationFailure(Field, message)]);
}
