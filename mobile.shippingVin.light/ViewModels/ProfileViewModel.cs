using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Auth;
using mobile.shippingVin.light.Services.Navigation;
using mobile.shippingVin.light.ViewModels.Auth;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Auth;
using shared.shippingVin.light.Contracts.Auth;

namespace mobile.shippingVin.light.ViewModels;

/// <summary>Profil (commun aux trois espaces) : identité, ville du client, déconnexion.</summary>
public sealed partial class ProfileViewModel(
    AuthSession session,
    IAuthApi auth,
    AppNavigator navigator,
    ILogger<ProfileViewModel> logger,
    IApiErrorPresenter errors) : ViewModelBase(errors)
{
    [ObservableProperty] public partial string FullName { get; set; } = "";
    [ObservableProperty] public partial string Initials { get; set; } = "";
    [ObservableProperty] public partial string? Contact { get; set; }
    [ObservableProperty] public partial string SpaceLabel { get; set; } = "";
    [ObservableProperty] public partial bool IsClient { get; set; }
    [ObservableProperty] public partial string CityName { get; set; } = "À choisir";

    public string Version => $"BOIT EXPRESS · version {AppInfo.Current.VersionString}";

    /// <summary>Bouton de test Crashlytics : présent uniquement dans les builds Debug.</summary>
#if DEBUG
    public bool CanTestCrash => true;
#else
    public bool CanTestCrash => false;
#endif

    /// <summary>Affiche le profil gardé avec la session, puis le rafraîchit en silence (hors ligne : on garde l'existant).</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        if (await session.GetUserAsync() is not { } user)
        {
            return;
        }

        await ShowAsync(user);
        try
        {
            var fresh = await auth.GetProfileAsync();
            await session.UpdateUserAsync(fresh);
            await ShowAsync(fresh);
        }
        catch (Exception ex) when (ApiErrors.Describe(ex) is not null || ApiErrors.IsCancellation(ex))
        {
            logger.LogDebug(ex, "Profil non rafraîchi.");
        }
    }

    private async Task ShowAsync(UserProfileResponse user)
    {
        var space = AppSpaces.For(await session.GetRolesAsync());
        FullName = user.FullName;
        Initials = InitialsOf(user.FullName);
        Contact = user.PhoneNumber ?? user.Email;
        IsClient = space == AppSpace.Client;
        SpaceLabel = space switch
        {
            AppSpace.Driver => "Livreur",
            AppSpace.Store => "Magasin",
            _ => "Âge vérifié", // l'inscription client refuse les mineurs
        };
        CityName = user.CityName ?? "À choisir";
    }

    [RelayCommand]
    private static Task ChangeCityAsync() =>
        Shell.Current.GoToAsync($"{Routes.ChangeCity}?{CityViewModel.ChangeModeParameter}={CityViewModel.ChangeMode}");

    [RelayCommand]
    private static Task AddressesAsync() => Shell.Current.GoToAsync(Routes.Addresses);

    [RelayCommand]
    private async Task SignOutAsync()
    {
        if (!await Shell.Current.DisplayAlertAsync("Se déconnecter", "Voulez-vous vous déconnecter de BOIT EXPRESS ?", "Se déconnecter", "Annuler"))
        {
            return;
        }

        IsBusy = true;
        try
        {
            await navigator.SignOutAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Plantage volontaire (Debug uniquement) pour vérifier Crashlytics : l'app se ferme, le rapport part
    /// au lancement suivant. Sur iOS, lancer l'app sans le débogueur attaché.
    /// </summary>
    [RelayCommand]
    private async Task TestCrashAsync()
    {
        if (!CanTestCrash
            || !await Shell.Current.DisplayAlertAsync("Tester Crashlytics", "L'app va se fermer volontairement. Relancez-la pour envoyer le rapport.", "Planter l'app", "Annuler"))
        {
            return;
        }

        // Hors de la commande (qui intercepte ses exceptions) : vraie exception non gérée sur le thread principal.
        MainThread.BeginInvokeOnMainThread(() =>
            throw new InvalidOperationException("Plantage forcé depuis le profil (test Crashlytics)."));
    }

    public static string InitialsOf(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..1].ToUpperInvariant(),
            _ => string.Concat(parts[0][..1], parts[^1][..1]).ToUpperInvariant(),
        };
    }
}
