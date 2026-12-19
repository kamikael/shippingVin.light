namespace mobile.shippingVin.light.Services.Diagnostics;

/// <summary>
/// Gestionnaire global : toute exception qui échappe au code (thread quelconque, tâche oubliée, appel natif)
/// est transmise à Crashlytics avec sa pile .NET, avant que le système ne ferme l'app.
/// Une tâche en échec non observée est seulement signalée : elle ne doit pas fermer l'app.
/// </summary>
public static class GlobalExceptionHandlers
{
    private static int _registered;
    private static Exception? _lastReported;

    public static void Register(ICrashReporter reporter)
    {
        if (Interlocked.Exchange(ref _registered, 1) == 1)
        {
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                Report(reporter, ex, e.IsTerminating ? "Plantage : exception non gérée" : "Exception non gérée");
            }
        };

        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Report(reporter, e.Exception, "Tâche en échec non observée");
            e.SetObserved();
        };

#if ANDROID
        // Exception .NET qui remonte dans une méthode appelée par Java (ex. un clic) : signalée, puis le plantage suit son cours.
        Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (_, e) =>
            Report(reporter, e.Exception, "Plantage : exception non gérée (Android)");
#elif IOS || MACCATALYST
        // Exception .NET qui traverse du code Objective-C : signalée avant l'arrêt de l'app.
        ObjCRuntime.Runtime.MarshalManagedException += (_, e) =>
            Report(reporter, e.Exception, "Plantage : exception non gérée (iOS)");
#endif
    }

    /// <summary>Sous Android, la même exception passe par deux de ces événements : on ne l'envoie qu'une fois.</summary>
    private static void Report(ICrashReporter reporter, Exception exception, string context)
    {
        if (ReferenceEquals(Interlocked.Exchange(ref _lastReported, exception), exception))
        {
            return;
        }

        reporter.Record(exception, context);
    }
}
