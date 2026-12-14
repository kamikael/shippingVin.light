using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Cities;

namespace mobile.shippingVin.light.ViewModels;

/// <summary>
/// Accueil provisoire du socle : vérifie la chaîne complète (API, polices, styles, erreurs réseau)
/// en chargeant les villes desservies. Remplacé par les vrais écrans (démarrage, connexion, Shell par rôle).
/// </summary>
public sealed partial class WelcomeViewModel(IReferenceDataApi referenceData, IApiErrorPresenter errors) : ViewModelBase(errors)
{
    public ObservableCollection<CityResponse> Cities { get; } = [];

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
}
