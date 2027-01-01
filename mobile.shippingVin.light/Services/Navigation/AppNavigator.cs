using CommunityToolkit.Maui.Alerts;
using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services.Auth;
using mobile.shippingVin.light.Services.Diagnostics;
using mobile.shippingVin.light.Shells;
using shared.shippingVin.light.Auth;
using shared.shippingVin.light.Contracts.Auth;

namespace mobile.shippingVin.light.Services.Navigation;

/// <summary>
/// Aiguillage entre les espaces de l'app : accueil / connexion (AuthShell) puis, selon le rôle du JWT,
/// ClientShell, DriverShell ou StoreShell. Change la page racine de la fenêtre.
/// </summary>
public sealed class AppNavigator
{
    public const string AdminNotSupported =
        "Ce compte est un compte administrateur : utilisez le back office BOIT EXPRESS sur ordinateur.";

    private readonly IServiceProvider _services;
    private readonly AuthSession _session;
    private readonly IEnumerable<ISignOutCleanup> _cleanups;
    private readonly ICrashReporter _crashes;
    private readonly ILogger<AppNavigator> _logger;

    public AppNavigator(
        IServiceProvider services,
        AuthSession session,
        IEnumerable<ISignOutCleanup> cleanups,
        ICrashReporter crashes,
        ILogger<AppNavigator> logger)
    {
        _services = services;
        _session = session;
        _cleanups = cleanups;
        _crashes = crashes;
        _logger = logger;

        // Refresh token expiré ou révoqué pendant l'utilisation : retour à l'accueil.
        _session.SessionExpired += (_, _) => MainThread.BeginInvokeOnMainThread(async () =>
        {
            await CleanUpAsync();
            ShowAuth();
            await Toast.Make("Votre session a expiré. Reconnectez-vous.").Show();
        });
    }

    /// <summary>
    /// Démarrage : session gardée (refresh token encore valide) → espace de l'utilisateur, sans appel réseau
    /// (fonctionne hors ligne) ; sinon accueil. Un jeton révoqué entre-temps sera refusé au premier appel → SessionExpired.
    /// </summary>
    public async Task StartAsync()
    {
        if (await _session.IsSignedInAsync())
        {
            await OpenSpaceAsync();
            return;
        }

        if (await _session.GetUserAsync() is not null)
        {
            await _session.SignOutAsync(); // session expirée : on nettoie ce qui reste
            await CleanUpAsync();
        }

        ShowAuth();
    }

    /// <summary>Après une connexion ou une inscription réussie.</summary>
    public async Task SignedInAsync(AuthResponse response)
    {
        await _session.SignInAsync(response);
        await OpenSpaceAsync();
    }

    /// <summary>Déconnexion : révocation (si réseau), stockage sécurisé, panier et cache vidés, retour à l'accueil.</summary>
    public async Task SignOutAsync()
    {
        await _services.GetRequiredService<Push.PushNotificationService>().SigningOutAsync(); // avant la révocation (appel authentifié)
        await _session.SignOutAsync();
        await CleanUpAsync();
        ShowAuth();
    }

    /// <summary>Ville du client enregistrée à l'inscription : entrée dans l'espace client.</summary>
    public Task CityChosenAsync() => OpenSpaceAsync();

    /// <summary>
    /// Thème changé (Profil › Apparence) : l'espace est recréé pour que toutes ses pages prennent les nouvelles couleurs,
    /// puis on revient sur l'onglet où était l'utilisateur.
    /// </summary>
    public async Task ReloadAsync()
    {
        var tab = Shell.Current?.CurrentState.Location.OriginalString.Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        await OpenSpaceAsync();
        if (tab is not null && Shell.Current is { } shell)
        {
            try
            {
                await shell.GoToAsync($"//{tab}", animate: false);
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                _logger.LogDebug(ex, "Onglet {Tab} introuvable après le changement de thème.", tab);
            }
        }
    }

    private async Task OpenSpaceAsync()
    {
        var space = AppSpaces.For(await _session.GetRolesAsync());
        if (space != AppSpace.None && await _session.GetUserAsync() is { } user)
        {
            _crashes.SetUser(user.Id, space); // id anonymisé + rôle dans les rapports de plantage
        }

        switch (space)
        {
            case AppSpace.Client:
                if ((await _session.GetUserAsync())?.CityId is null)
                {
                    ShowAuth(_services.GetRequiredService<AuthShell>().WithCityOnboarding());
                }
                else
                {
                    SetRoot(_services.GetRequiredService<ClientShell>());
                }

                break;

            case AppSpace.Driver:
                // Comme le client, le livreur doit avoir une ville par défaut (celle où il livre).
                if ((await _session.GetUserAsync())?.CityId is null)
                {
                    ShowAuth(_services.GetRequiredService<AuthShell>().WithCityOnboarding());
                }
                else
                {
                    SetRoot(_services.GetRequiredService<DriverShell>());
                }

                break;

            case AppSpace.Store:
                SetRoot(_services.GetRequiredService<StoreShell>());
                break;

            default:
                _logger.LogInformation("Compte sans espace mobile (administrateur) : déconnexion.");
                await _session.SignOutAsync();
                await CleanUpAsync();
                var shell = ShowAuth();
                await shell.DisplayAlertAsync("Espace non disponible", AdminNotSupported, "OK");
                break;
        }
    }

    private AuthShell ShowAuth(AuthShell? shell = null)
    {
        shell ??= _services.GetRequiredService<AuthShell>();
        SetRoot(shell);
        return shell;
    }

    private void SetRoot(Page page)
    {
        var window = Application.Current?.Windows.FirstOrDefault()
            ?? throw new InvalidOperationException("Aucune fenêtre ouverte.");
        window.Page = page;
        if (page is ClientShell or DriverShell or StoreShell)
        {
            // Espace affiché : jeton des notifications push envoyé, notification touchée (app fermée) ouverte.
            _ = _services.GetRequiredService<Push.PushNotificationService>().SignedInAsync();
        }
    }

    private async Task CleanUpAsync()
    {
        _crashes.ClearUser();
        foreach (var cleanup in _cleanups)
        {
            try
            {
                await cleanup.CleanAsync();
            }
            catch (Exception ex)
            {
                // Un nettoyage raté ne doit pas bloquer la déconnexion.
                _logger.LogWarning(ex, "Nettoyage {Cleanup} en échec.", cleanup.GetType().Name);
            }
        }
    }
}
