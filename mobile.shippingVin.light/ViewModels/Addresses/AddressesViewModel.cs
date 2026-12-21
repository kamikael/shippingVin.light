using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Addresses;

namespace mobile.shippingVin.light.ViewModels.Addresses;

/// <summary>« Mes adresses » (depuis le Profil) : liste, adresse par défaut, ajout et modification.</summary>
public sealed partial class AddressesViewModel(IAddressesApi addresses, IApiErrorPresenter errors) : ViewModelBase(errors)
{
    public ObservableCollection<AddressItem> Addresses { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty), nameof(CanAdd), nameof(LimitReached))]
    public partial bool IsLoaded { get; set; }

    public bool IsEmpty => IsLoaded && Addresses.Count == 0;

    public bool CanAdd => IsLoaded && Addresses.Count < AddressText.MaxPerClient;

    public bool LimitReached => IsLoaded && Addresses.Count >= AddressText.MaxPerClient;

    public string LimitText => $"{AddressText.MaxPerClient} adresses au maximum : supprimez-en une pour en ajouter une autre.";

    [RelayCommand]
    private async Task LoadAsync()
    {
        var list = await RunAsync(() => addresses.GetMineAsync());
        if (list is null)
        {
            return;
        }

        Addresses.Clear();
        foreach (var address in list)
        {
            Addresses.Add(new AddressItem(address));
        }

        IsLoaded = false; // force la notification même si déjà chargé
        IsLoaded = true;
    }

    [RelayCommand]
    private static Task AddAsync() => Shell.Current.GoToAsync(Routes.AddressForm);

    [RelayCommand]
    private static Task EditAsync(AddressItem item) =>
        Shell.Current.GoToAsync(Routes.AddressForm, new ShellNavigationQueryParameters
        {
            [AddressFormViewModel.AddressParameter] = item.Address,
        });
}

/// <summary>Une ligne de « Mes adresses » (maquette : nom, « Par défaut », ville · quartier, précisions, état GPS).</summary>
public sealed class AddressItem(AddressResponse address)
{
    public AddressResponse Address { get; } = address;

    public string Label => Address.Label;

    public bool IsDefault => Address.IsDefault;

    public string Place => $"{Address.CityName} · {Address.District}, {Address.Street}";

    public string? Details => Address.Details;

    public bool HasDetails => !string.IsNullOrWhiteSpace(Address.Details);

    public bool HasPosition => Address.HasPosition;

    public string PositionText => Address.HasPosition
        ? "Position enregistrée"
        : "Sans position GPS · le livreur vous appellera";
}
