namespace api.shippingVin.light.Storage;

/// <summary>Section « Storage ».</summary>
public class StorageOptions
{
    public const string SectionName = "Storage";

    /// <summary>Fichiers publics (servis en statique). Relatif au dossier de l'application ou absolu.</summary>
    public string PublicRootPath { get; set; } = "wwwroot/uploads";

    /// <summary>Documents privés : hors de wwwroot, jamais servis en statique.</summary>
    public string PrivateRootPath { get; set; } = "App_Data/private";

    /// <summary>Chemin HTTP des fichiers publics.</summary>
    public string RequestPath { get; set; } = "/uploads";

    /// <summary>
    /// Début des URL renvoyées (ex. « https://api-test.boitexpress.cm »).
    /// Vide : l'API complète avec l'adresse de la requête.
    /// </summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    public long MaxFileBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>Largeur max des images après redimensionnement (allège le mobile).</summary>
    public int MaxImageWidth { get; set; } = 1200;
}
