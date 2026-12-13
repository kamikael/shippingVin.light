using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Storage;

namespace api.shippingVin.light.Storage;

/// <summary>
/// Stockage sur le disque du serveur, pour le pilote.
/// - Public : {PublicRootPath}/{dossier}/{nom}, servi en statique sous /uploads.
/// - Privé : {PrivateRootPath}/{nom}, lisible uniquement via GET /api/v1/files/private/{nom} (admin).
/// Pour passer au cloud : nouvelle implémentation de IFileStorage, enregistrée à la place de celle-ci dans Program.cs.
/// </summary>
public sealed partial class LocalFileStorage : IFileStorage
{
    private static readonly HashSet<string> PublicFolders = [FileFolders.Products, FileFolders.Stores, FileFolders.Profiles];
    private static readonly string PrivateUrlPrefix = "/" + ApiRoutes.Files.Base + "/private/";

    private readonly StorageOptions _options;

    public LocalFileStorage(IOptions<StorageOptions> options, IWebHostEnvironment environment)
    {
        _options = options.Value;
        PublicRootPath = Path.GetFullPath(Path.Combine(environment.ContentRootPath, _options.PublicRootPath));
        PrivateRootPath = Path.GetFullPath(Path.Combine(environment.ContentRootPath, _options.PrivateRootPath));
        Directory.CreateDirectory(PublicRootPath);
        Directory.CreateDirectory(PrivateRootPath);
    }

    public string PublicRootPath { get; }

    public string PrivateRootPath { get; }

    public async Task<string> SaveAsync(Stream content, string folder, string fileName, CancellationToken cancellationToken = default)
    {
        var path = $"{folder}/{fileName}";
        var fullPath = Resolve(path) ?? throw new ArgumentException($"Chemin de fichier invalide : {path}");
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await using (var file = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            await content.CopyToAsync(file, cancellationToken);
        }

        return GetUrl(path);
    }

    public Task DeleteAsync(string url, CancellationToken cancellationToken = default)
    {
        var path = PathFromUrl(url);
        var fullPath = path is null ? null : Resolve(path);
        if (fullPath is not null && File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public string GetUrl(string path)
    {
        var (folder, name) = Split(path) ?? throw new ArgumentException($"Chemin de fichier invalide : {path}");
        var baseUrl = _options.PublicBaseUrl.TrimEnd('/');

        return folder == FileFolders.Private
            ? $"{baseUrl}{PrivateUrlPrefix}{name}"
            : $"{baseUrl}{_options.RequestPath.TrimEnd('/')}/{folder}/{name}";
    }

    public Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default)
    {
        var fullPath = Resolve(path);
        Stream? stream = fullPath is not null && File.Exists(fullPath)
            ? new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null;

        return Task.FromResult(stream);
    }

    /// <summary>« dossier/nom » à partir d'une URL publique ou privée (absolue ou relative), ou null si elle n'est pas d'ici.</summary>
    private string? PathFromUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.RelativeOrAbsolute, out var uri))
        {
            return null;
        }

        var absolutePath = uri.IsAbsoluteUri ? uri.AbsolutePath : url.Split('?', '#')[0];

        if (absolutePath.StartsWith(PrivateUrlPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return $"{FileFolders.Private}/{absolutePath[PrivateUrlPrefix.Length..]}";
        }

        var publicPrefix = _options.RequestPath.TrimEnd('/') + "/";
        return absolutePath.StartsWith(publicPrefix, StringComparison.OrdinalIgnoreCase)
            ? absolutePath[publicPrefix.Length..]
            : null;
    }

    /// <summary>Chemin disque d'un « dossier/nom » valide ; null si le dossier est inconnu ou le nom suspect (« ../ », etc.).</summary>
    private string? Resolve(string path)
    {
        if (Split(path) is not var (folder, name))
        {
            return null;
        }

        return folder == FileFolders.Private
            ? Path.Combine(PrivateRootPath, name)
            : Path.Combine(PublicRootPath, folder, name);
    }

    private static (string Folder, string Name)? Split(string path)
    {
        var parts = path.Split('/');
        if (parts.Length != 2 || !SafeFileName().IsMatch(parts[1]))
        {
            return null;
        }

        var folder = parts[0];
        return folder == FileFolders.Private || PublicFolders.Contains(folder) ? (folder, parts[1]) : null;
    }

    /// <summary>Noms générés par l'API uniquement : Guid + extension connue.</summary>
    [GeneratedRegex(@"^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\.(jpg|png|webp|pdf)$")]
    internal static partial Regex SafeFileName();
}
