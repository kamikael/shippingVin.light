using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Orders;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.StoreOrders;

/// <summary>
/// « Commandes du magasin » : « En direct », onglets Nouvelles (3) / En cours (4) / Terminées, statut et ligne d'aide
/// par commande, « Marquer comme prête » au statut « À préparer ».
/// </summary>
public sealed partial class StoreOrdersViewModel(
    IStoreOrdersApi storeOrders,
    OrderUpdates updates,
    NewOrderAlert alert,
    TimeProvider time,
    IApiErrorPresenter errors) : StoreOrdersLiveViewModel(storeOrders, updates, alert, time, errors)
{
    private readonly OrderUpdates _updates = updates;

    public ObservableCollection<StoreOrderItem> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNewTab), nameof(IsInProgressTab), nameof(IsDoneTab))]
    public partial StoreOrderTab Tab { get; set; } = StoreOrderTab.New;

    [ObservableProperty] public partial string NewTitle { get; set; } = "Nouvelles";
    [ObservableProperty] public partial string InProgressTitle { get; set; } = "En cours";
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial string EmptyText { get; set; } = "";
    [ObservableProperty] public partial bool IsLive { get; set; }

    public bool IsNewTab => Tab == StoreOrderTab.New;
    public bool IsInProgressTab => Tab == StoreOrderTab.InProgress;
    public bool IsDoneTab => Tab == StoreOrderTab.Done;

    [RelayCommand]
    private async Task SelectTabAsync(string tab)
    {
        Tab = Enum.Parse<StoreOrderTab>(tab);
        await LoadAsync(quiet: false);
    }

    protected override async Task LoadAsync(bool quiet)
    {
        var tab = Tab;
        var list = quiet ? await QuietAsync(() => StoreOrders.GetOrdersAsync(tab)) : await RunAsync(() => StoreOrders.GetOrdersAsync(tab));
        IsLive = _updates.IsConnected;
        if (list is null || tab != Tab)
        {
            return;
        }

        NewTitle = list.NewCount > 0 ? $"Nouvelles ({list.NewCount})" : "Nouvelles";
        InProgressTitle = list.InProgressCount > 0 ? $"En cours ({list.InProgressCount})" : "En cours";

        var now = Time.GetUtcNow();
        Items.Clear();
        foreach (var order in list.Items)
        {
            Items.Add(new StoreOrderItem(order, now));
        }

        IsEmpty = Items.Count == 0;
        EmptyText = tab switch
        {
            StoreOrderTab.New => "Aucune commande à accepter pour le moment. Les nouvelles commandes arrivent ici en direct.",
            StoreOrderTab.InProgress => "Aucune commande en cours.",
            _ => "Aucune commande terminée.",
        };
    }
}
