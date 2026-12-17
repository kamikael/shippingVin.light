using Microsoft.Extensions.Logging;
namespace mobile.shippingVin.light;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
        RouteRegistry.RegisterOnce();

        // Filet de sécurité : une tâche oubliée en échec ne doit jamais fermer l'app.
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            services.GetService<ILogger<App>>()?.LogError(e.Exception, "Tâche en échec non observée.");
            e.SetObserved();
        };
    }

    /// <summary>Démarrage sur le logo ; AppNavigator ouvre ensuite l'espace de l'utilisateur (session gardée) ou l'accueil.</summary>
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_services.GetRequiredService<Pages.StartupPage>());
}
