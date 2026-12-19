namespace mobile.shippingVin.light;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
        RouteRegistry.RegisterOnce();
        // Exceptions non gérées et tâches en échec non observées : Services/Diagnostics/GlobalExceptionHandlers (Crashlytics).
    }

    /// <summary>Démarrage sur le logo ; AppNavigator ouvre ensuite l'espace de l'utilisateur (session gardée) ou l'accueil.</summary>
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_services.GetRequiredService<Pages.StartupPage>());
}
