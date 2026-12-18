using Microsoft.Extensions.Options;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Storage;

namespace api.shippingVin.light.Storage;

/// <summary>
/// Vérifie qu'une URL envoyée par un client désigne bien un fichier produit par l'endpoint d'envoi
/// (dossier attendu, nom généré par l'API) : on n'enregistre jamais d'URL externe arbitraire.
/// </summary>
public sealed class FileUrls(IOptions<StorageOptions> options)
{
    private static readonly string PrivatePrefix = "/" + ApiRoutes.Files.Base + "/private/";

    public bool IsPublicFile(string? url, string folder)
    {
        var path = PathOf(url);
        var prefix = $"{options.Value.RequestPath.TrimEnd('/')}/{folder}/";
        return path is not null
            && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && LocalFileStorage.SafeFileName().IsMatch(path[prefix.Length..]);
    }

    public bool IsPrivateFile(string? url)
    {
        var path = PathOf(url);
        return path is not null
            && path.StartsWith(PrivatePrefix, StringComparison.OrdinalIgnoreCase)
            && LocalFileStorage.SafeFileName().IsMatch(path[PrivatePrefix.Length..]);
    }

    public bool IsStoreImage(string? url) => IsPublicFile(url, FileFolders.Stores);

    /// <summary>
    /// Forme enregistrée en base d'une URL de fichier reçue d'un client : chemin seul (« /uploads/products/… »),
    /// précédé de Storage:PublicBaseUrl si elle est configurée. Sans cela, l'adresse utilisée par le client
    /// pour l'envoi (localhost, 10.0.2.2, IP du réseau local…) serait figée en base et l'image cassée ailleurs.
    /// À appeler sur des URL déjà validées (IsPublicFile / IsPrivateFile).
    /// </summary>
    public string ToStored(string url) => options.Value.PublicBaseUrl.TrimEnd('/') + (PathOf(url) ?? url);

    private static string? PathOf(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.RelativeOrAbsolute, out var uri))
        {
            return null;
        }

        return uri.IsAbsoluteUri ? uri.AbsolutePath : url;
    }
}
