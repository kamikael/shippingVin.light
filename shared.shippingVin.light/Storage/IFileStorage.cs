namespace shared.shippingVin.light.Storage;

/// <summary>
/// Stockage de fichiers, indépendant du fournisseur : disque local pour le pilote, stockage cloud (S3, Azure Blob…) plus tard.
/// Les entités enregistrent l'URL renvoyée par <see cref="SaveAsync"/>.
/// </summary>
public interface IFileStorage
{
    /// <summary>
    /// Enregistre le fichier dans <paramref name="folder"/> (voir <see cref="FileFolders"/>) et renvoie son URL.
    /// Le dossier <see cref="FileFolders.Private"/> n'est jamais servi publiquement.
    /// </summary>
    /// <param name="fileName">Nom généré par le serveur (ex. « 0193….jpg »), jamais celui envoyé par le client.</param>
    Task<string> SaveAsync(Stream content, string folder, string fileName, CancellationToken cancellationToken = default);

    /// <summary>Supprime le fichier désigné par son URL. Sans effet s'il n'existe pas.</summary>
    Task DeleteAsync(string url, CancellationToken cancellationToken = default);

    /// <summary>URL d'un fichier à partir de son chemin « dossier/nom ».</summary>
    string GetUrl(string path);

    /// <summary>Ouvre un fichier en lecture à partir de son chemin « dossier/nom », ou null s'il n'existe pas.</summary>
    Task<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default);
}

/// <summary>Dossiers de rangement.</summary>
public static class FileFolders
{
    public const string Products = "products";
    public const string Stores = "stores";
    public const string Profiles = "profiles";

    /// <summary>Documents sensibles (CNI, permis, licence, registre du commerce) : lecture réservée aux admins.</summary>
    public const string Private = "private";
}
