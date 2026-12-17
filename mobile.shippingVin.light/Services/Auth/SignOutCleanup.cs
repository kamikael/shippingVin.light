using Microsoft.Extensions.Logging;

namespace mobile.shippingVin.light.Services.Auth;

/// <summary>
/// Données locales à effacer à la déconnexion (cache, panier…). Chaque fonctionnalité qui garde des données
/// de l'utilisateur sur l'appareil enregistre la sienne : <c>services.AddSingleton&lt;ISignOutCleanup, …&gt;()</c>.
/// </summary>
public interface ISignOutCleanup
{
    Task CleanAsync();
}

/// <summary>Vide le dossier cache de l'app (photos préparées pour l'envoi, fichiers temporaires).</summary>
public sealed class CacheDirectoryCleanup(ILogger<CacheDirectoryCleanup> logger) : ISignOutCleanup
{
    public Task CleanAsync() => Task.Run(() =>
    {
        var cache = new DirectoryInfo(FileSystem.CacheDirectory);
        if (!cache.Exists)
        {
            return;
        }

        foreach (var entry in cache.EnumerateFileSystemInfos())
        {
            try
            {
                if (entry is DirectoryInfo directory)
                {
                    directory.Delete(recursive: true);
                }
                else
                {
                    entry.Delete();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Fichier encore ouvert (image en cours d'affichage) : il sera écrasé ou purgé par le système.
                logger.LogDebug(ex, "Cache : {Entry} non supprimé.", entry.Name);
            }
        }
    });
}
