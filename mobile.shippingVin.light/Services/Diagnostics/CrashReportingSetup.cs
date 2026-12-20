using Microsoft.Maui.LifecycleEvents;
#if FIREBASE
using Plugin.Firebase.Crashlytics;
#endif

namespace mobile.shippingVin.light.Services.Diagnostics;

/// <summary>
/// Démarrage de Firebase Crashlytics (Android et iOS) et du gestionnaire global d'exceptions.
/// FIREBASE est défini par le .csproj seulement si le fichier de configuration Firebase de la plateforme est présent
/// (il n'est jamais commité) : sans lui, l'app démarre normalement, sans Crashlytics.
/// </summary>
public static class CrashReportingSetup
{
    public static MauiAppBuilder UseCrashReporting(this MauiAppBuilder builder)
    {
        builder.Services.AddSingleton<ICrashReporter, CrashReporter>();

#if FIREBASE && ANDROID
        builder.ConfigureLifecycleEvents(events => events.AddAndroid(android => android.OnCreate((activity, _) =>
            StartFirebase(() => Plugin.Firebase.Core.Platforms.Android.CrossFirebase.Initialize(activity, () => Platform.CurrentActivity!)))));
#elif FIREBASE && IOS
        builder.ConfigureLifecycleEvents(events => events.AddiOS(ios => ios.WillFinishLaunching((_, _) =>
        {
            StartFirebase(() => Plugin.Firebase.Core.Platforms.iOS.CrossFirebase.Initialize());
            return false;
        })));
#endif

        return builder;
    }

#if FIREBASE
    /// <summary>
    /// Firebase mal configuré (ressource absente, fichier d'un autre projet…) : l'app démarre quand même,
    /// sans Crashlytics. Un outil de diagnostic ne doit jamais empêcher l'utilisation de l'app.
    /// </summary>
    private static void StartFirebase(Action initialize)
    {
        try
        {
            initialize();
            CrossFirebaseCrashlytics.Current.SetCrashlyticsCollectionEnabled(true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Crashlytics désactivé : Firebase n'a pas pu démarrer. {ex}");
        }
    }
#endif

    /// <summary>À appeler une fois l'app construite : branche les événements d'exception sur le rapporteur.</summary>
    public static MauiApp RegisterGlobalExceptionHandlers(this MauiApp app)
    {
        GlobalExceptionHandlers.Register(app.Services.GetRequiredService<ICrashReporter>());
        return app;
    }
}
