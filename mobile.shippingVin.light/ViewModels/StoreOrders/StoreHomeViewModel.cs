using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Orders;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Stores;

namespace mobile.shippingVin.light.ViewModels.StoreOrders;

/// <summary>
/// « Accueil du magasin » : logo, nom, « Espace magasin · Akwa, Douala », interrupteur ouvert/fermé (pause côté client),
/// tuiles du jour et « À accepter maintenant » (accepter / refuser directement).
/// </summary>
public sealed partial class StoreHomeViewModel(
    IStoreOrdersApi storeOrders,
    IStoreSpaceApi storeSpace,
    OrderUpdates updates,
    NewOrderAlert alert,
    TimeProvider time,
    IApiErrorPresenter errors) : StoreOrdersLiveViewModel(storeOrders, updates, alert, time, errors)
{
    private bool _applyingSwitch;
    private string? _logoUrl;

    public ObservableCollection<StoreOrderItem> ToAccept { get; } = [];

    [ObservableProperty] public partial bool IsLoaded { get; set; }
    [ObservableProperty] public partial string StoreName { get; set; } = "";
    [ObservableProperty] public partial ImageSource? Logo { get; set; }
    [ObservableProperty] public partial string Location { get; set; } = "";
    [ObservableProperty] public partial bool IsOpen { get; set; }
    [ObservableProperty] public partial string OpenLabel { get; set; } = "";
    [ObservableProperty] public partial string OrdersToday { get; set; } = "0";
    [ObservableProperty] public partial string ToAcceptCount { get; set; } = "0";
    [ObservableProperty] public partial string SalesToday { get; set; } = "";
    [ObservableProperty] public partial string NetToday { get; set; } = "";
    [ObservableProperty] public partial bool HasToAccept { get; set; }

    protected override async Task LoadAsync(bool quiet)
    {
        var dashboard = quiet ? await QuietAsync(() => StoreOrders.GetDashboardAsync()) : await RunAsync(() => StoreOrders.GetDashboardAsync());
        if (dashboard is null)
        {
            return;
        }

        StoreName = dashboard.StoreName;
        if (Logo is null || dashboard.LogoUrl != _logoUrl)
        {
            // Même logo : on garde la même image (sinon elle est redécodée à chaque relecture, toutes les 15 s).
            _logoUrl = dashboard.LogoUrl;
            Logo = ApiImages.Source(dashboard.LogoUrl);
        }

        Location = dashboard.Address.Contains(dashboard.CityName, StringComparison.OrdinalIgnoreCase)
            ? $"Espace magasin · {dashboard.Address}"
            : $"Espace magasin · {dashboard.Address}, {dashboard.CityName}";
        _applyingSwitch = true;
        IsOpen = dashboard.IsAcceptingOrders;
        _applyingSwitch = false;
        UpdateOpenLabel();
        OrdersToday = dashboard.OrdersToday.ToString();
        ToAcceptCount = dashboard.ToAccept.ToString();
        SalesToday = Formats.Fcfa(dashboard.SalesToday);
        NetToday = Formats.Fcfa(dashboard.NetToday);

        var now = Time.GetUtcNow();
        ToAccept.Clear();
        foreach (var order in dashboard.ToAcceptNow)
        {
            ToAccept.Add(new StoreOrderItem(order, now));
        }

        HasToAccept = ToAccept.Count > 0;
        IsLoaded = true;
    }

    /// <summary>Interrupteur : fermé = les clients voient le magasin fermé et ne peuvent plus commander.</summary>
    async partial void OnIsOpenChanged(bool value)
    {
        UpdateOpenLabel();
        if (_applyingSwitch)
        {
            return;
        }

        var profile = await RunAsync(() => storeSpace.SetAcceptingOrdersAsync(new SetAcceptingOrdersRequest(value)));
        if (profile is null)
        {
            _applyingSwitch = true;
            IsOpen = !value; // échec : on remet l'interrupteur comme avant
            _applyingSwitch = false;
            UpdateOpenLabel();
        }
    }

    private void UpdateOpenLabel() =>
        OpenLabel = IsOpen ? "Ouvert : vous recevez les commandes" : "Fermé : les clients ne peuvent pas commander";

    [RelayCommand]
    private Task SeeAllAsync() => Shell.Current.GoToAsync("//store-orders");
}
