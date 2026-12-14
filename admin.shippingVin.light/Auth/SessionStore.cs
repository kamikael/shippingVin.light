using System.Security.Cryptography;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;

namespace admin.shippingVin.light.Auth;

/// <summary>Où la session est conservée (navigateur en production, mémoire dans les tests).</summary>
public interface ISessionStorage
{
    ValueTask<AdminSession?> GetAsync();
    ValueTask SetAsync(AdminSession session);
    ValueTask DeleteAsync();
}

/// <summary>
/// Stockage local du navigateur, chiffré (ProtectedLocalStorage) : la session survit à la fermeture de l'onglet
/// tant que le refresh token est valide.
/// </summary>
public sealed class BrowserSessionStorage(ProtectedLocalStorage storage, ILogger<BrowserSessionStorage> logger) : ISessionStorage
{
    private const string Key = "boitexpress.admin.session";

    public async ValueTask<AdminSession?> GetAsync()
    {
        try
        {
            var result = await storage.GetAsync<AdminSession>(Key);
            return result.Success ? result.Value : null;
        }
        catch (CryptographicException ex)
        {
            // Clés de chiffrement changées (redéploiement sans clés persistées) : session illisible, on repart à zéro.
            logger.LogWarning(ex, "Session admin illisible : suppression.");
            await storage.DeleteAsync(Key);
            return null;
        }
    }

    public ValueTask SetAsync(AdminSession session) => storage.SetAsync(Key, session);

    public ValueTask DeleteAsync() => storage.DeleteAsync(Key);
}

/// <summary>Session de l'onglet, lue une fois dans le stockage puis gardée en mémoire pour le circuit.</summary>
public sealed class SessionStore(ISessionStorage storage)
{
    private AdminSession? _session;
    private bool _loaded;

    public async ValueTask<AdminSession?> GetAsync()
    {
        if (!_loaded)
        {
            _session = await storage.GetAsync();
            _loaded = true;
        }

        return _session;
    }

    public async ValueTask SaveAsync(AdminSession session)
    {
        _session = session;
        _loaded = true;
        await storage.SetAsync(session);
    }

    public async ValueTask ClearAsync()
    {
        _session = null;
        _loaded = true;
        await storage.DeleteAsync();
    }
}
