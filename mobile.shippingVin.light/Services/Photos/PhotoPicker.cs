using Microsoft.Extensions.Logging;

namespace mobile.shippingVin.light.Services.Photos;

/// <summary>Photo prête à envoyer : JPEG compressé (1200 px max, qualité 80 %), copié dans le cache de l'app.</summary>
public sealed record PickedPhoto(string FilePath);

/// <summary>Prise ou choix de photos de produit, déjà compressées pour l'envoi.</summary>
public interface IPhotoPicker
{
    bool CanCapture { get; }

    /// <summary>Appareil photo. null si l'utilisateur annule.</summary>
    Task<PickedPhoto?> CaptureAsync();

    /// <summary>Galerie, au plus <paramref name="max"/> photos (vide si l'utilisateur annule).</summary>
    Task<IReadOnlyList<PickedPhoto>> PickAsync(int max);
}

/// <summary>Accès refusé ou indisponible ; le message est prêt à afficher.</summary>
public sealed class PhotoAccessException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class PhotoPicker(IMediaPicker mediaPicker, ILogger<PhotoPicker> logger) : IPhotoPicker
{
    public const int MaxSize = 1200;
    public const int JpegQuality = 80;

    // Le redimensionnement, la compression et la rotation selon l'EXIF sont faits par MAUI (MediaPicker .NET 10).
    // PreserveMetaData = false : on ne publie pas la position GPS du magasin avec la photo.
    private static MediaPickerOptions Options(int limit = 1) => new()
    {
        Title = "Photo du produit",
        MaximumWidth = MaxSize,
        MaximumHeight = MaxSize,
        CompressionQuality = JpegQuality,
        RotateImage = true,
        PreserveMetaData = false,
        SelectionLimit = limit,
    };

    public bool CanCapture => mediaPicker.IsCaptureSupported;

    public async Task<PickedPhoto?> CaptureAsync()
    {
        var result = await Guard(() => mediaPicker.CapturePhotoAsync(Options()), "l'appareil photo");
        return result is null ? null : await PrepareAsync(result);
    }

    public async Task<IReadOnlyList<PickedPhoto>> PickAsync(int max)
    {
        if (max <= 0)
        {
            return [];
        }

        var results = await Guard(() => mediaPicker.PickPhotosAsync(Options(max)), "vos photos") ?? [];

        // Certaines galeries Android ignorent la limite : on la fait respecter ici.
        var photos = new List<PickedPhoto>();
        foreach (var result in results.Where(r => r is not null).Take(max))
        {
            photos.Add(await PrepareAsync(result));
        }

        return photos;
    }

    private async Task<T?> Guard<T>(Func<Task<T?>> open, string what)
    {
        try
        {
            return await open();
        }
        catch (PermissionException ex)
        {
            throw new PhotoAccessException($"Autorisez l'accès à {what} dans les réglages du téléphone.", ex);
        }
        catch (FeatureNotSupportedException ex)
        {
            throw new PhotoAccessException($"Impossible d'ouvrir {what} sur cet appareil.", ex);
        }
    }

    /// <summary>Copie dans le cache (le fichier d'origine peut disparaître) et garantit un JPEG compressé.</summary>
    private async Task<PickedPhoto> PrepareAsync(FileResult result)
    {
        var path = Path.Combine(FileSystem.CacheDirectory, $"product-photo-{Guid.NewGuid():N}.jpg");

        await using (var source = await result.OpenReadAsync())
        await using (var target = File.Create(path))
        {
            await source.CopyToAsync(target);
        }

        if (!IsJpeg(path))
        {
            // Rare (HEIC, WebP conservés par certains appareils) : on réencode nous-mêmes.
            logger.LogInformation("Photo {ContentType} réencodée en JPEG.", result.ContentType);
            await ReencodeAsJpegAsync(path);
        }

        return new PickedPhoto(path);
    }

    private static bool IsJpeg(string path)
    {
        Span<byte> header = stackalloc byte[3];
        using var file = File.OpenRead(path);
        return file.Read(header) == 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF;
    }

    private static async Task ReencodeAsJpegAsync(string path)
    {
#if ANDROID || IOS || MACCATALYST
        Microsoft.Maui.Graphics.IImage image;
        await using (var input = File.OpenRead(path))
        {
            image = Microsoft.Maui.Graphics.Platform.PlatformImage.FromStream(input);
        }

        using (image)
        {
            using var resized = image.Width > MaxSize || image.Height > MaxSize ? image.Downsize(MaxSize, false) : image;
            await using var output = File.Create(path);
            await resized.SaveAsync(output, Microsoft.Maui.Graphics.ImageFormat.Jpeg, JpegQuality / 100f);
        }
#else
        await Task.CompletedTask;
#endif
    }
}
