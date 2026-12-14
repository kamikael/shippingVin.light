using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace mobile.shippingVin.light.Services.Auth;

/// <summary>Lecture / écriture de la session dans le stockage sécurisé, avec cache mémoire.</summary>
public sealed class SessionStore(ISecureStorage secureStorage, ILogger<SessionStore> logger)
{
    private const string Key = "boitexpress.session";

    private StoredSession? _session;
    private bool _loaded;

    public async Task<StoredSession?> GetAsync()
    {
        if (_loaded)
        {
            return _session;
        }

        try
        {
            var json = await secureStorage.GetAsync(Key);
            _session = json is null ? null : JsonSerializer.Deserialize(json, MobileJsonContext.Default.StoredSession);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        {
            // Stockage illisible (sauvegarde restaurée sur un autre appareil, format changé) : on repart sans session.
            logger.LogWarning(ex, "Session illisible : suppression.");
            secureStorage.Remove(Key);
            _session = null;
        }

        _loaded = true;
        return _session;
    }

    public async Task SaveAsync(StoredSession session)
    {
        _session = session;
        _loaded = true;
        await secureStorage.SetAsync(Key, JsonSerializer.Serialize(session, MobileJsonContext.Default.StoredSession));
    }

    public Task ClearAsync()
    {
        _session = null;
        _loaded = true;
        secureStorage.Remove(Key);
        return Task.CompletedTask;
    }
}
