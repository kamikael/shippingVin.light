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
        {
            Plugin.Firebase.Core.Platforms.Android.CrossFirebase.Initialize(activity, () => Platform.CurrentActivity!);
            CrossFirebaseCrashlytics.Current.SetCrashlyticsCollectionEnabled(true);
        })));
#elif FIREBASE && IOS
        builder.ConfigureLifecycleEvents(events => events.AddiOS(ios => ios.WillFinishLaunching((_, _) =>
        {
            Plugin.Firebase.Core.Platforms.iOS.CrossFirebase.Initialize();
            CrossFirebaseCrashlytics.Current.SetCrashlyticsCollectionEnabled(true);
            return false;
        })));
#endif

        return builder;
    }

    /// <summary>À appeler une fois l'app construite : branche les événements d'exception sur le rapporteur.</summary>
    public static MauiApp RegisterGlobalExceptionHandlers(this MauiApp app)
    {
        GlobalExceptionHandlers.Register(app.Services.GetRequiredService<ICrashReporter>());
        return app;
    }
}
