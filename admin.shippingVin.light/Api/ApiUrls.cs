using Microsoft.Extensions.Options;

namespace admin.shippingVin.light.Api;

/// <summary>
/// Adresses des fichiers publics servis par l'API (logo, façade). L'API renvoie des URL relatives (« /uploads/… »)
/// tant qu'aucune adresse publique n'est configurée chez elle : on les complète avec Api:BaseUrl.
/// </summary>
public sealed class ApiUrls(IOptions<ApiOptions> options)
{
    public string? Absolute(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var absolute) && absolute.Scheme is "http" or "https"
            ? absolute.ToString()
            : new Uri(new Uri(options.Value.BaseUrl), url).ToString();
    }

    /// <summary>Identifiant d'un document privé pour IFilesApi.GetPrivateAsync : dernier segment de son URL.</summary>
    public static string PrivateFileId(string fileUrl) => fileUrl.TrimEnd('/').Split('/')[^1];

    /// <summary>Type MIME d'un document d'après son extension (PDF ou image).</summary>
    public static string ContentType(string fileUrl) => Path.GetExtension(PrivateFileId(fileUrl)).ToLowerInvariant() switch
    {
        ".pdf" => "application/pdf",
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg",
    };
}
