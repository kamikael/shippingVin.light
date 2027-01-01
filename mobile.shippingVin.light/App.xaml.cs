namespace mobile.shippingVin.light;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
        services.GetRequiredService<Services.Theme.ThemeService>().ApplySaved(); // thème clair / sombre choisi dans le Profil
        services.GetRequiredService<Services.Push.PushNotificationService>().Start(); // notifications touchées, nouveaux jetons
        RouteRegistry.RegisterOnce();
        // Exceptions non gérées et tâches en échec non observées : Services/Diagnostics/GlobalExceptionHandlers (Crashlytics).
    }

    /// <summary>Démarrage sur le logo ; AppNavigator ouvre ensuite l'espace de l'utilisateur (session gardée) ou l'accueil.</summary>
    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(_services.GetRequiredService<Pages.StartupPage>());
        window.Resumed += (_, _) => Services.AppLifecycle.RaiseResumed(); // suivi de commande : relecture au retour
        return window;
    }
}
