using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Controls;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Auth;
using mobile.shippingVin.light.Services.Location;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Addresses;
using shared.shippingVin.light.Contracts.Cities;
using shared.shippingVin.light.Geo;
using DeviceLocation = Microsoft.Maui.Devices.Sensors.Location;

namespace mobile.shippingVin.light.ViewModels.Addresses;

/// <summary>
/// « Nouvelle adresse » / modification : nom, ville, quartier, rue ou repère, précisions, position GPS facultative
/// (« Je suis à cette adresse : me localiser », puis épingle ajustable sur la carte), adresse par défaut.
/// Sans GPS ou permission refusée, l'adresse s'enregistre quand même : le livreur appellera.
/// </summary>
public sealed partial class AddressFormViewModel(
    IAddressesApi addresses,
    IReferenceDataApi referenceData,
    ILocationService location,
    AuthSession session,
    IApiErrorPresenter errors) : ViewModelBase(errors), IQueryAttributable
{
    public const string AddressParameter = "address";

    public const string Home = "Maison";
    public const string Office = "Bureau";
    public const string Other = "Autre";

    private AddressResponse? _editing;
    private bool _loaded;

    public ObservableCollection<Choice> LabelChoices { get; } = [new(Home), new(Office), new(Other)];

    public ObservableCollection<CityChoiceItem> Cities { get; } = [];

    [ObservableProperty] public partial string Title { get; set; } = "Nouvelle adresse";

    [ObservableProperty] public partial bool IsOtherLabel { get; set; }
    [ObservableProperty] public partial string? CustomLabel { get; set; }
    [ObservableProperty] public partial string? District { get; set; }
    [ObservableProperty] public partial string? Street { get; set; }
    [ObservableProperty] public partial string? Details { get; set; }
    [ObservableProperty] public partial bool IsDefault { get; set; }

    /// <summary>L'adresse par défaut ne peut pas être « décochée » : on en choisit une autre.</summary>
    [ObservableProperty] public partial bool IsDefaultLocked { get; set; }

    // ---------- Position ----------

    /// <summary>Position de l'épingle (liée à la carte) ; null = sans GPS.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPosition), nameof(LocateText), nameof(ShowPositionText), nameof(ShowMapHint))]
    public partial DeviceLocation? Pin { get; set; }

    [ObservableProperty] public partial string? PositionText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLocate))]
    public partial bool IsLocating { get; set; }

    /// <summary>Permission refusée, GPS coupé… : explication, la saisie manuelle reste possible.</summary>
    [ObservableProperty] public partial string? LocateMessage { get; set; }

    public bool HasPosition => Pin is not null;

    public bool CanLocate => !IsLocating;

    /// <summary>Sans carte (texte seul), la position est décrite sous le bouton.</summary>
    public bool ShowPositionText => HasPosition;

    /// <summary>Consigne « faites glisser la carte », seulement quand la carte est affichée.</summary>
    public bool ShowMapHint => LocationPicker.IsSupported && HasPosition;

    public string LocateText => HasPosition ? "Actualiser ma position" : "Je suis à cette adresse : me localiser";

    // ---------- Erreurs sous les champs ----------
    [ObservableProperty] public partial string? LabelError { get; set; }
    [ObservableProperty] public partial string? CityError { get; set; }
    [ObservableProperty] public partial string? DistrictError { get; set; }
    [ObservableProperty] public partial string? StreetError { get; set; }
    [ObservableProperty] public partial string? DetailsError { get; set; }
    [ObservableProperty] public partial string? PositionError { get; set; }

    public bool IsEditing => _editing is not null;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue(AddressParameter, out var value) && value is AddressResponse address)
        {
            _editing = address;
            Title = "Modifier l'adresse";
            OnPropertyChanged(nameof(IsEditing));
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_loaded)
        {
            return;
        }

        var cities = await RunAsync(() => referenceData.GetCitiesAsync());
        if (cities is null)
        {
            return;
        }

        Cities.Clear();
        foreach (var city in cities.OrderBy(c => c.Name, StringComparer.CurrentCulture))
        {
            Cities.Add(new CityChoiceItem(city));
        }

        if (_editing is { } a)
        {
            Fill(a);
        }
        else
        {
            SelectLabel(Home);
            var myCity = (await session.GetUserAsync())?.CityId;
            SelectCity(Cities.FirstOrDefault(c => c.City.Id == myCity) ?? Cities.FirstOrDefault());
        }

        _loaded = true;
    }

    private void Fill(AddressResponse a)
    {
        if (a.Label is Home or Office)
        {
            SelectLabel(a.Label);
        }
        else
        {
            SelectLabel(Other);
            CustomLabel = a.Label == Other ? null : a.Label;
        }

        SelectCity(Cities.FirstOrDefault(c => c.City.Id == a.CityId));
        if (Cities.All(c => !c.IsSelected))
        {
            CityError = $"{a.CityName} n'est plus desservie : choisissez une autre ville.";
        }

        District = a.District;
        Street = a.Street;
        Details = a.Details;
        IsDefault = a.IsDefault;
        IsDefaultLocked = a.IsDefault;
        if (a is { Latitude: { } lat, Longitude: { } lng })
        {
            Pin = new DeviceLocation(lat, lng);
            PositionText = "Position enregistrée";
        }
    }

    // ---------- Choix ----------

    [RelayCommand]
    private void SelectLabel(string label)
    {
        foreach (var choice in LabelChoices)
        {
            choice.IsSelected = choice.Name == label;
        }

        IsOtherLabel = label == Other;
        LabelError = null;
    }

    [RelayCommand]
    private void SelectCity(CityChoiceItem? city)
    {
        foreach (var item in Cities)
        {
            item.IsSelected = item == city;
        }

        CityError = null;
        CheckZone();
    }

    // ---------- Position ----------

    [RelayCommand]
    private async Task LocateAsync()
    {
        IsLocating = true;
        LocateMessage = null;
        try
        {
            var result = await location.LocateAsync();
            if (result.Status != LocateStatus.Found)
            {
                LocateMessage = result.Message;
                return;
            }

            Pin = new DeviceLocation(result.Latitude, result.Longitude);
            PositionText = "Position trouvée";
            var place = await location.DescribeAsync(result.Latitude, result.Longitude);
            if (place is not null)
            {
                PositionText = $"Position trouvée : {place}";
                if (string.IsNullOrWhiteSpace(District) && place.Split(',')[0] is { Length: > 0 } area && !area.StartsWith("Près de", StringComparison.Ordinal))
                {
                    District = area.Trim(); // pré-rempli, modifiable
                }
            }
        }
        finally
        {
            IsLocating = false;
        }
    }

    [RelayCommand]
    private void RemovePosition()
    {
        Pin = null;
        PositionText = null;
        PositionError = null;
    }

    /// <summary>L'épingle a bougé (carte) : on revérifie la zone ; le texte suit.</summary>
    partial void OnPinChanged(DeviceLocation? oldValue, DeviceLocation? newValue)
    {
        if (oldValue is not null && newValue is not null)
        {
            PositionText = "Position ajustée sur la carte";
        }

        CheckZone();
    }

    /// <summary>Même contrôle que l'API : position à moins du rayon de livraison du centre de la ville.</summary>
    private bool CheckZone()
    {
        PositionError = null;
        if (Pin is not { } pin || Cities.FirstOrDefault(c => c.IsSelected)?.City is not { } city)
        {
            return true;
        }

        if (DeliveryZone.Contains(city.Latitude, city.Longitude, city.DeliveryRadiusKm, pin.Latitude, pin.Longitude))
        {
            return true;
        }

        var km = DeliveryZone.DistanceKm(city.Latitude, city.Longitude, pin.Latitude, pin.Longitude);
        PositionError = string.Create(CultureInfo.GetCultureInfo("fr-FR"),
            $"Cette position est à {km:0} km du centre de {city.Name}, hors de la zone de livraison ({city.DeliveryRadiusKm} km). Vérifiez la ville, déplacez l'épingle ou retirez la position.");
        return false;
    }

    // ---------- Enregistrement ----------

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!Validate())
        {
            return;
        }

        var label = IsOtherLabel
            ? (string.IsNullOrWhiteSpace(CustomLabel) ? Other : CustomLabel.Trim())
            : LabelChoices.First(c => c.IsSelected).Name;
        var request = new SaveAddressRequest(
            label,
            Cities.First(c => c.IsSelected).City.Id,
            District!.Trim(),
            Street!.Trim(),
            string.IsNullOrWhiteSpace(Details) ? null : Details.Trim(),
            Pin?.Latitude,
            Pin?.Longitude,
            IsDefault);

        var saved = await SubmitAsync(
            () => _editing is { } a ? addresses.UpdateAsync(a.Id, request) : addresses.CreateAsync(request),
            ShowServerErrors);
        if (saved is null)
        {
            return;
        }

        await Shell.Current.GoToAsync("..");
        await Toast.Make(IsEditing ? "Adresse enregistrée." : $"Adresse « {saved.Label} » ajoutée.").Show();
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (_editing is not { } a
            || !await Shell.Current.DisplayAlertAsync("Supprimer l'adresse", $"Supprimer « {a.Label} » ? Vos commandes passées ne changent pas.", "Supprimer", "Annuler"))
        {
            return;
        }

        if (await RunAsync(() => addresses.DeleteAsync(a.Id)))
        {
            await Shell.Current.GoToAsync("..");
            await Toast.Make("Adresse supprimée.").Show();
        }
    }

    private bool Validate()
    {
        LabelError = IsOtherLabel && CustomLabel?.Trim().Length > AddressText.LabelMaxLength
            ? $"Nom trop long ({AddressText.LabelMaxLength} caractères maximum)."
            : null;
        CityError = Cities.Any(c => c.IsSelected) ? null : "Choisissez la ville.";
        DistrictError = Required(District, "Indiquez le quartier.", AddressText.DistrictMaxLength);
        StreetError = Required(Street, "Indiquez la rue ou un point de repère.", AddressText.StreetMaxLength);
        DetailsError = Details?.Trim().Length > AddressText.DetailsMaxLength
            ? $"Précisions trop longues ({AddressText.DetailsMaxLength} caractères maximum)."
            : null;
        var inZone = CheckZone();

        return inZone && LabelError is null && CityError is null && DistrictError is null && StreetError is null && DetailsError is null;
    }

    private static string? Required(string? value, string message, int max) =>
        string.IsNullOrWhiteSpace(value) ? message
        : value.Trim().Length > max ? $"Texte trop long ({max} caractères maximum)."
        : null;

    private bool ShowServerErrors(Exception ex)
    {
        if (ApiErrors.Code(ex) is "address_out_of_zone")
        {
            PositionError = ApiErrors.Title(ex);
            return true;
        }

        if (ApiErrors.Code(ex) is "city_unavailable")
        {
            CityError = ApiErrors.Title(ex);
            return true;
        }

        var fields = ApiErrors.FieldErrors(ex);
        if (fields.Count == 0)
        {
            return false;
        }

        string? Get(string key) => fields.TryGetValue(key, out var message) ? message : null;
        LabelError = Get(nameof(SaveAddressRequest.Label));
        CityError = Get(nameof(SaveAddressRequest.CityId));
        DistrictError = Get(nameof(SaveAddressRequest.District));
        StreetError = Get(nameof(SaveAddressRequest.Street));
        DetailsError = Get(nameof(SaveAddressRequest.Details));
        PositionError = Get("Position") ?? Get(nameof(SaveAddressRequest.Latitude)) ?? Get(nameof(SaveAddressRequest.Longitude));
        return true;
    }
}

/// <summary>Puce de choix (nom de l'adresse).</summary>
public sealed partial class Choice(string name) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>Puce de ville (avec son centre et son rayon, pour le contrôle de zone).</summary>
public sealed partial class CityChoiceItem(CityResponse city) : ObservableObject
{
    public CityResponse City { get; } = city;

    public string Name => City.Name;

    [ObservableProperty] public partial bool IsSelected { get; set; }
}
