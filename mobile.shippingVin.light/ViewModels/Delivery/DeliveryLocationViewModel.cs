using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services.Location;
using shared.shippingVin.light.Contracts.Orders;

namespace mobile.shippingVin.light.ViewModels.Delivery;

/// <summary>
/// Bloc « Me localiser » + « Précisions pour le livreur » (écran 09 « Où vous livrer ? », écran 11b suivi). Pas de carte :
/// la position GPS est envoyée telle quelle et décrite en texte (« Position trouvée : Akwa, près de la rue Joss »).
/// Permission refusée ou GPS coupé : message, le client remplit seulement les précisions et le livreur l'appellera.
/// L'écran qui l'utilise l'expose (ex. <c>public DeliveryLocationViewModel Delivery { get; }</c>) et l'affiche avec
/// <c>&lt;controls:DeliveryLocationView BindingContext="{Binding Delivery}" /&gt;</c>.
/// </summary>
public sealed partial class DeliveryLocationViewModel(ILocationService location) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPosition), nameof(LocateText))]
    public partial (double Latitude, double Longitude)? Position { get; private set; }

    /// <summary>Lieu lisible (quartier + rue), null si le téléphone ne sait pas le nommer.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PositionText))]
    public partial string? Place { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DetailsLength))]
    public partial string? Details { get; set; }

    [ObservableProperty] public partial string? DetailsError { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLocate))]
    public partial bool IsLocating { get; private set; }

    /// <summary>Permission refusée, GPS coupé, position introuvable : explication.</summary>
    [ObservableProperty] public partial string? LocateMessage { get; private set; }

    public bool HasPosition => Position is not null;

    public bool CanLocate => !IsLocating;

    public string LocateText => HasPosition ? "Actualiser ma position" : "Me localiser";

    public string? PositionText => HasPosition
        ? (Place is null ? "Position trouvée" : $"Position trouvée : {Place}")
        : null;

    public string DetailsLength => $"{Details?.Length ?? 0} / {DeliveryLandmark.DetailsMaxLength}";

    public int DetailsMaxLength => DeliveryLandmark.DetailsMaxLength;

    /// <summary>Repère envoyé au livreur : lieu trouvé + précisions.</summary>
    public string? Landmark => DeliveryLandmark.Compose(Place, Details);

    [RelayCommand(CanExecute = nameof(CanLocate))]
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

            Place = null;
            Position = (result.Latitude, result.Longitude);
            Place = await location.DescribeAsync(result.Latitude, result.Longitude);
            DetailsError = null;
        }
        finally
        {
            IsLocating = false;
            LocateCommand.NotifyCanExecuteChanged();
        }
    }

    partial void OnPositionChanged((double Latitude, double Longitude)? value) => OnPropertyChanged(nameof(PositionText));

    partial void OnDetailsChanged(string? value) => DetailsError = null;

    /// <summary>Sans position, les précisions sont obligatoires (le livreur appellera le client).</summary>
    public bool Validate()
    {
        DetailsError = !HasPosition && string.IsNullOrWhiteSpace(Details)
            ? "Touchez « Me localiser » ou indiquez des précisions (ex. « face pharmacie du Rond-point ») : le livreur vous appellera."
            : null;
        return DetailsError is null;
    }

    /// <summary>Adresse à joindre à la commande (écran 09).</summary>
    public DeliveryAddressRequest ToOrderRequest(string phone) =>
        new(Position?.Latitude, Position?.Longitude, Landmark, phone);

    /// <summary>Position indiquée depuis le suivi (écran 11b).</summary>
    public UpdateDeliveryLocationRequest ToUpdateRequest() =>
        new(Position?.Latitude, Position?.Longitude, Landmark);

    /// <summary>Reprend l'adresse déjà donnée pour la commande (retour sur l'écran 09).</summary>
    public void Prefill(double? latitude, double? longitude, string? landmark)
    {
        if (latitude is { } lat && longitude is { } lng)
        {
            Position = (lat, lng);
        }

        Details ??= landmark;
    }

    /// <summary>Erreur renvoyée par l'API (hors zone, validation) à afficher sous le bloc.</summary>
    public void ShowServerError(string message) => DetailsError = message;
}
