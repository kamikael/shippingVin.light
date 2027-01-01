using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Auth;
using mobile.shippingVin.light.Configuration;
using mobile.shippingVin.light.Services.Navigation;
using mobile.shippingVin.light.Services.Theme;
using mobile.shippingVin.light.ViewModels.Auth;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Auth;
using shared.shippingVin.light.Contracts.Auth;

namespace mobile.shippingVin.light.ViewModels;

/// <summary>
/// Profil (maquette 13, commun aux trois espaces) : initiales, nom, téléphone, badge (« Âge vérifié » après une première
/// remise avec contrôle de la pièce ; « Livreur », « Magasin »), ville du client, Apparence (Clair / Sombre, mémorisée),
/// Aide et réclamations (WhatsApp ou appel vers le numéro réglé par l'admin, sinon e-mail), déconnexion, version.
/// Mes adresses, Notifications, Conditions d'utilisation et Confidentialité viendront avec leurs tickets (SHIP-121, 65, 73).
/// </summary>
public sealed partial class ProfileViewModel(
    AuthSession session,
    IAuthApi auth,
    IReferenceDataApi referenceData,
    AppNavigator navigator,
    ThemeService theme,
    ILogger<ProfileViewModel> logger,
    IApiErrorPresenter errors) : ViewModelBase(errors)
{
    [ObservableProperty] public partial string FullName { get; set; } = "";
    [ObservableProperty] public partial string Initials { get; set; } = "";
    [ObservableProperty] public partial string? Contact { get; set; }
    [ObservableProperty] public partial string SpaceLabel { get; set; } = "";

    /// <summary>Badge sous le nom : « Âge vérifié » (client vérifié), « Livreur », « Magasin » ; caché sinon.</summary>
    [ObservableProperty] public partial bool HasBadge { get; set; }
    [ObservableProperty] public partial bool IsClient { get; set; }
    [ObservableProperty] public partial string CityName { get; set; } = "À choisir";

    public string Version => $"BOIT EXPRESS · version {AppInfo.Current.VersionString} (pilote)";

    /// <summary>Apparence : « Clair » ou « Sombre » sélectionné.</summary>
    public bool IsLight => theme.Current == AppThemeChoice.Light;

    public bool IsDark => theme.Current == AppThemeChoice.Dark;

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
        Contact = user.PhoneNumber is { } phone ? DisplayPhone(phone) : user.Email;
        IsClient = space == AppSpace.Client;
        SpaceLabel = space switch
        {
            AppSpace.Driver => "Livreur",
            AppSpace.Store => "Magasin",
            _ => "Âge vérifié", // après une première remise avec contrôle de la pièce
        };
        HasBadge = space != AppSpace.Client || user.AgeVerified;
        CityName = user.CityName ?? "À choisir";
    }

    [RelayCommand]
    private static Task ChangeCityAsync() =>
        Shell.Current.GoToAsync($"{Routes.ChangeCity}?{CityViewModel.ChangeModeParameter}={CityViewModel.ChangeMode}");

    /// <summary>« Clair » / « Sombre » : mémorisé sur le téléphone ; l'espace est recréé dans le nouveau thème.</summary>
    [RelayCommand]
    private async Task ChooseThemeAsync(AppThemeChoice choice)
    {
        if (theme.Set(choice))
        {
            await navigator.ReloadAsync();
        }
    }

    /// <summary>
    /// « Aide et réclamations » : WhatsApp ou appel vers le numéro du support réglé par l'admin ;
    /// sans numéro (ou hors ligne), e-mail du support.
    /// </summary>
    [RelayCommand]
    private async Task HelpAsync()
    {
        string? phone = null;
        try
        {
            phone = (await referenceData.GetSupportContactAsync()).PhoneNumber;
        }
        catch (Exception ex) when (ApiErrors.Describe(ex) is not null || ApiErrors.IsCancellation(ex))
        {
            logger.LogDebug(ex, "Numéro du support non lu.");
        }

        if (phone is null)
        {
            await SupportContact.WriteAsync("Aide et réclamations");
            return;
        }

        const string whatsApp = "WhatsApp", call = "Appeler";
        var choice = await Shell.Current.DisplayActionSheetAsync($"Support BOIT EXPRESS · {DisplayPhone(phone)}", "Annuler", null, whatsApp, call);
        try
        {
            if (choice == whatsApp)
            {
                await Launcher.Default.OpenAsync(new Uri($"https://wa.me/{phone.TrimStart('+')}"));
            }
            else if (choice == call && PhoneDialer.Default.IsSupported)
            {
                PhoneDialer.Default.Open(phone);
            }
        }
        catch (Exception ex) // ni WhatsApp ni navigateur, ou pas de téléphone
        {
            logger.LogWarning(ex, "Contact du support impossible.");
            await Shell.Current.DisplayAlertAsync("Support", $"Contactez-nous au {DisplayPhone(phone)}.", "OK");
        }
    }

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

    /// <summary>« +237 6 77 45 89 12 » (Cameroun) ; les autres numéros restent tels quels.</summary>
    public static string DisplayPhone(string phone) =>
        phone.StartsWith("+237", StringComparison.Ordinal) && phone.Length == 13
            ? $"+237 {phone[4]} {phone[5..7]} {phone[7..9]} {phone[9..11]} {phone[11..13]}"
            : phone;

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
