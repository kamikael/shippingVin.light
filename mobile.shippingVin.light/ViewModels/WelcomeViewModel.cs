using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Auth;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Contracts.Cities;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels;

/// <summary>
/// Accueil provisoire du socle : vérifie la chaîne complète (API, polices, styles, erreurs réseau)
/// en chargeant les villes desservies. Remplacé par les vrais écrans (démarrage, connexion, Shell par rôle).
/// En Debug, un accès développeur permet d'ouvrir l'espace magasin avec un compte magasin.
/// </summary>
public sealed partial class WelcomeViewModel(
    IReferenceDataApi referenceData,
    IAuthApi auth,
    AuthSession session,
    IApiErrorPresenter errors) : ViewModelBase(errors)
{
    public ObservableCollection<CityResponse> Cities { get; } = [];

#if DEBUG
    public bool ShowDevTools => true;
#else
    public bool ShowDevTools => false;
#endif

    [ObservableProperty] public partial string? DevIdentifier { get; set; }
    [ObservableProperty] public partial string? DevPassword { get; set; }

    [RelayCommand]
    private async Task LoadAsync()
    {
        var cities = await RunAsync(() => referenceData.GetCitiesAsync());
        if (cities is null)
        {
            return;
        }

        Cities.Clear();
        foreach (var city in cities)
        {
            Cities.Add(city);
        }
    }

    /// <summary>Debug uniquement : connexion d'un compte magasin puis ouverture de « Produits ».</summary>
    [RelayCommand]
    private async Task OpenStoreProductsAsync()
    {
        if (!ShowDevTools)
        {
            return;
        }

        if (!await session.IsSignedInAsync())
        {
            if (string.IsNullOrWhiteSpace(DevIdentifier) || string.IsNullOrEmpty(DevPassword))
            {
                await Shell.Current.DisplayAlertAsync("Espace magasin", "Saisissez l'identifiant et le mot de passe d'un compte magasin.", "OK");
                return;
            }

            var response = await RunAsync(() => auth.LoginAsync(new LoginRequest(DevIdentifier.Trim(), DevPassword)));
            if (response is null)
            {
                return;
            }

            if (!response.User.Roles.Contains(UserRole.Store))
            {
                await Shell.Current.DisplayAlertAsync("Espace magasin", "Ce compte n'est pas un compte magasin.", "OK");
                return;
            }

            await session.SignInAsync(response);
        }

        await Shell.Current.GoToAsync(Routes.StoreProducts);
    }

    [RelayCommand]
    private Task DevSignOutAsync() => session.SignOutAsync();
}
