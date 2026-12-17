using mobile.shippingVin.light.Configuration;

namespace mobile.shippingVin.light.Services;

/// <summary>
/// Images servies par l'API. Les URL de fichiers renvoyées par l'API sont relatives (« /uploads/products/… »)
/// tant qu'aucune adresse publique n'est configurée côté serveur : on les complète avec l'adresse de l'API.
/// </summary>
public static class ApiImages
{
    private static readonly TimeSpan CacheValidity = TimeSpan.FromDays(7);

    public static Uri? ToAbsolute(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https"
            ? absolute
            : new Uri(new Uri(ApiConfiguration.BaseUrl), url);
    }

    /// <summary>Image distante mise en cache (les fichiers d'un nom donné ne changent jamais).</summary>
    public static ImageSource? Source(string? url) => ToAbsolute(url) is { } uri
        ? new UriImageSource { Uri = uri, CachingEnabled = true, CacheValidity = CacheValidity }
        : null;
}
