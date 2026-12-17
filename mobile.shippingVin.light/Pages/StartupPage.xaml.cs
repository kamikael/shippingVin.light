using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services.Navigation;

namespace mobile.shippingVin.light.Pages;

public partial class StartupPage : ContentPage
{
    private readonly AppNavigator _navigator;
    private readonly ILogger<StartupPage> _logger;
    private bool _started;

    public StartupPage(AppNavigator navigator, ILogger<StartupPage> logger)
    {
        InitializeComponent();
        _navigator = navigator;
        _logger = logger;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        if (_started)
        {
            return;
        }

        _started = true;

        // Après l'affichage : la page racine de la fenêtre va être remplacée.
        Dispatcher.Dispatch(async () =>
        {
            try
            {
                await _navigator.StartAsync();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Démarrage impossible : retour à l'accueil.");
                await _navigator.SignOutAsync();
            }
        });
    }
}
