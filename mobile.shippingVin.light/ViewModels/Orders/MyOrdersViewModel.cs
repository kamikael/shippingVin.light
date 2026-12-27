using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Orders;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Orders;

/// <summary>Carte d'une commande dans « Mes commandes ».</summary>
public sealed class MyOrderItem(OrderSummaryResponse order, TimeProvider time)
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    public OrderSummaryResponse Order { get; } = order;
    public string Title { get; } = $"{order.Reference} · {order.StoreName}";
    public string Status { get; } = order.Status switch
    {
        OrderStatus.RejectedByStore => "Refusée",
        _ => OrderStatusLabels.Of(order.Status),
    };

    public bool IsDelivered => Order.Status == OrderStatus.Delivered;
    public bool IsRefused => Order.Status == OrderStatus.RejectedByStore;
    public bool IsInProgress => !IsFinished(Order.Status);
    public bool IsOtherFinished => !IsInProgress && !IsDelivered && !IsRefused;

    /// <summary>« Aujourd'hui, 18 h 02 · 2 articles · 33 500 FCFA » ou « 4 déc. · 3 articles · 41 000 FCFA ».</summary>
    public string Meta => $"{When()} · {OrderTexts.Articles(Order.ItemCount)} · {Formats.Thousands(Order.Total)} FCFA";

    /// <summary>« Motif du magasin : produit en rupture de stock. Montant remboursé sur MTN MoMo. »</summary>
    public string? Note
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Order.RejectionReason))
            {
                var reason = Order.RejectionReason.Trim();
                parts.Add($"Motif du magasin : {char.ToLower(reason[0], French)}{reason[1..]}");
            }

            var operatorName = OrderTexts.OperatorShort(Order.PaymentMethod);
            if (Order.Refund == PaymentStatus.Refunded)
            {
                parts.Add($"Montant remboursé sur {operatorName}.");
            }
            else if (Order.Refund == PaymentStatus.RefundPending)
            {
                parts.Add($"Remboursement en cours sur {operatorName}.");
            }

            return parts.Count == 0 ? null : string.Join(" ", parts);
        }
    }

    public bool HasNote => Note is not null;

    public static bool IsFinished(OrderStatus status) => status == OrderStatus.Delivered || OrderTexts.IsStopped(status);

    private string When()
    {
        var local = DateTime.SpecifyKind(Order.CreatedAt, DateTimeKind.Utc).ToLocalTime();
        var today = time.GetLocalNow().Date;
        return local.Date == today
            ? $"Aujourd'hui, {local:HH' h 'mm}"
            : local.ToString(local.Year == today.Year ? "d MMM" : "d MMM yyyy", French);
    }
}

/// <summary>
/// « Mes commandes » : sections « En cours » (« Suivre ma commande ») et « Terminées » (« Commander à nouveau » ;
/// commande refusée : motif du magasin et remboursement Mobile Money). Mise à jour en direct et au retour dans l'app.
/// </summary>
public sealed partial class MyOrdersViewModel(
    IOrdersApi orders,
    OrderUpdates updates,
    ReorderService reorder,
    TimeProvider time,
    IApiErrorPresenter errors) : ViewModelBase(errors)
{
    private const int PageSize = 50;

    public ObservableCollection<MyOrderItem> InProgress { get; } = [];

    public ObservableCollection<MyOrderItem> Finished { get; } = [];

    [ObservableProperty] public partial bool HasInProgress { get; set; }
    [ObservableProperty] public partial bool HasFinished { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial bool IsRefreshing { get; set; }

    public async Task AppearAsync()
    {
        updates.StatusChanged += OnStatusChanged;
        AppLifecycle.Resumed += OnResumed;
        updates.Reconnected += OnResumed;
        _ = updates.EnsureConnectedAsync();
        await LoadAsync();
    }

    public void Disappear()
    {
        updates.StatusChanged -= OnStatusChanged;
        AppLifecycle.Resumed -= OnResumed;
        updates.Reconnected -= OnResumed;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        var page = await RunAsync(() => orders.GetMineAsync(1, PageSize));
        IsRefreshing = false;
        if (page is null)
        {
            return;
        }

        InProgress.Clear();
        Finished.Clear();
        foreach (var order in page.Items)
        {
            var item = new MyOrderItem(order, time);
            (item.IsInProgress ? InProgress : Finished).Add(item);
        }

        HasInProgress = InProgress.Count > 0;
        HasFinished = Finished.Count > 0;
        IsEmpty = !HasInProgress && !HasFinished;
    }

    /// <summary>« Suivre ma commande » : avant le paiement Mobile Money, écran 08b ; ensuite le suivi (11 / 11b).</summary>
    [RelayCommand]
    private Task FollowAsync(MyOrderItem item)
    {
        var waiting = OrderTexts.IsMobileMoney(item.Order.PaymentMethod)
            && item.Order.Status is OrderStatus.Placed or OrderStatus.AcceptedByStore or OrderStatus.AwaitingPayment;
        var route = waiting ? Routes.OrderWaiting : Routes.OrderTracking;
        return Shell.Current.GoToAsync($"{route}?{OrderLiveViewModel.ReferenceParameter}={Uri.EscapeDataString(item.Order.Reference)}");
    }

    /// <summary>« Commander à nouveau » : mêmes articles dans le panier (s'ils sont encore disponibles).</summary>
    [RelayCommand]
    private async Task ReorderAsync(MyOrderItem item)
    {
        var order = await RunAsync(() => orders.GetAsync(item.Order.Reference));
        if (order is null)
        {
            return;
        }

        if (reorder.WouldReplaceCart(order) && !await Shell.Current.DisplayAlertAsync("Remplacer votre panier ?",
                "Votre panier contient déjà des articles. Ils seront remplacés par ceux de cette commande.", "Remplacer", "Annuler"))
        {
            return;
        }

        var result = await RunAsync(() => reorder.ReorderAsync(order));
        if (result is null)
        {
            return;
        }

        await Toast.Make(result.Message).Show();
        if (result.Added > 0)
        {
            await Shell.Current.GoToAsync("//client-cart");
        }
    }

    [RelayCommand]
    private Task BrowseStoresAsync() => Shell.Current.GoToAsync("//client-home");

    private async void OnStatusChanged(object? sender, OrderStatusChangedEvent e) => await LoadAsync();

    private async void OnResumed(object? sender, EventArgs e) => await MainThread.InvokeOnMainThreadAsync(LoadAsync);
}
