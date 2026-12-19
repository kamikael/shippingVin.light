using Microsoft.Extensions.Logging;
using shared.shippingVin.light.Auth;
using shared.shippingVin.light.Diagnostics;
#if FIREBASE
using Plugin.Firebase.Crashlytics;
#endif

namespace mobile.shippingVin.light.Services.Diagnostics;

/// <summary>
/// Rapports de plantage (Firebase Crashlytics sur Android et iOS).
/// Sans fichier de configuration Firebase (google-services.json / GoogleService-Info.plist), ou sous Windows,
/// les erreurs vont seulement dans les logs de l'app.
/// </summary>
public interface ICrashReporter
{
    /// <summary>Utilisateur connecté : id anonymisé (<see cref="AnonymousUserId"/>) et rôle, jamais le nom ni le téléphone.</summary>
    void SetUser(Guid userId, AppSpace space);

    /// <summary>Déconnexion : les plantages suivants ne sont plus rattachés à l'utilisateur.</summary>
    void ClearUser();

    /// <summary>Erreur non gérée ou inattendue : apparaît comme « non fatale » dans Crashlytics (envoyée au prochain lancement si hors ligne).</summary>
    void Record(Exception exception, string context);
}

public sealed class CrashReporter(ILogger<CrashReporter> logger) : ICrashReporter
{
    public const string RoleKey = "role";

    public void SetUser(Guid userId, AppSpace space)
    {
        var anonymousId = AnonymousUserId.For(userId);
        Run(c =>
        {
            c.SetUserId(anonymousId);
            c.SetCustomKey(RoleKey, RoleOf(space));
        });
    }

    public void ClearUser() => Run(c =>
    {
        c.SetUserId("");
        c.SetCustomKey(RoleKey, "anonyme");
    });

    public void Record(Exception exception, string context)
    {
        logger.LogError(exception, "Erreur non gérée ({Context}).", context);
        Run(c =>
        {
            c.Log(context);
            c.RecordException(exception);
        });
    }

    public static string RoleOf(AppSpace space) => space switch
    {
        AppSpace.Client => "client",
        AppSpace.Driver => "livreur",
        AppSpace.Store => "magasin",
        _ => "anonyme",
    };

#if FIREBASE
    private void Run(Action<IFirebaseCrashlytics> action)
    {
        try
        {
            action(CrossFirebaseCrashlytics.Current);
        }
        catch (Exception ex)
        {
            // Le rapporteur ne doit jamais provoquer lui-même un plantage.
            logger.LogWarning(ex, "Crashlytics indisponible.");
        }
    }
#else
    // Pas de Crashlytics sur cette plateforme ou sans configuration Firebase : logs uniquement.
    private static void Run(Action<NoCrashlytics> action)
    {
    }

    private sealed class NoCrashlytics
    {
        public void SetUserId(string identifier) { }
        public void SetCustomKey(string key, string value) { }
        public void Log(string message) { }
        public void RecordException(Exception exception) { }
    }
#endif
}
