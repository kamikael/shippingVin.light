using Microsoft.Extensions.Logging;
namespace mobile.shippingVin.light;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;

        // Filet de sécurité : une tâche oubliée en échec ne doit jamais fermer l'app.
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            services.GetService<ILogger<App>>()?.LogError(e.Exception, "Tâche en échec non observée.");
            e.SetObserved();
        };
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_services.GetRequiredService<AppShell>());
}
