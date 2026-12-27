using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Orders;
using mobile.shippingVin.light.ViewModels.Delivery;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Orders;

/// <summary>
/// Écrans 11 « Suivi de commande » et 11b « Suivi, paiement à la livraison » : statut du paiement et de la commande,
/// frise en direct. 11b : « Indiquez où vous livrer » tant que l'adresse manque, « À payer au livreur, en espèces ».
/// 11 : rappel de la pièce d'identité et « Appeler le magasin ».
/// </summary>
public sealed partial class OrderTrackingViewModel(
    IOrdersApi orders,
    OrderUpdates updates,
    DeliveryLocationViewModel delivery,
    ReorderService reorder,
    IApiErrorPresenter errors) : OrderLiveViewModel(orders, updates, errors)
{
    private string _storePhone = "";

    public DeliveryLocationViewModel Delivery { get; } = delivery;

    public ObservableCollection<OrderStep> Steps { get; } = [];

    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial string PaymentChip { get; set; } = "";
    [ObservableProperty] public partial bool IsPaidChip { get; set; }
    [ObservableProperty] public partial string StatusChip { get; set; } = "";
    [ObservableProperty] public partial bool IsCash { get; set; }
    [ObservableProperty] public partial bool NeedsAddress { get; set; }
    [ObservableProperty] public partial string CashText { get; set; } = "";
    [ObservableProperty] public partial bool IsStopped { get; set; }
    [ObservableProperty] public partial string StoppedTitle { get; set; } = "";
    [ObservableProperty] public partial string? StoppedText { get; set; }
    [ObservableProperty] public partial bool CanCallStore { get; set; }

    /// <summary>« Livraison estimée 18 h 40 – 18 h 50 » : affichée dès que l'API la donne.</summary>
    [ObservableProperty] public partial string? EstimatedDelivery { get; set; }

    protected override Task OnOrderLoadedAsync(OrderResponse order)
    {
        var mobileMoney = OrderTexts.IsMobileMoney(order.PaymentMethod);
        Title = $"Commande {order.Reference}";
        Subtitle = $"{order.StoreName} · {OrderTexts.Articles(OrderTexts.ItemCount(order))}";
        IsCash = !mobileMoney;
        IsPaidChip = mobileMoney && order.PaidAt is not null;
        PaymentChip = mobileMoney
            ? (order.PaidAt is not null ? "Paiement réussi" : OrderTexts.PaymentLabel(order.PaymentMethod))
            : "Paiement à la livraison";
        StatusChip = OrderStatusLabels.Of(order.Status);
        CashText = Formats.Fcfa(order.Total);
        IsStopped = OrderTexts.IsStopped(order.Status);
        StoppedTitle = OrderTexts.StoppedTitle(order.Status);
        StoppedText = order.RejectionReason;
        _storePhone = order.StorePhone;
        // 11 : « Appeler le magasin » ; 11b : « Commander à nouveau » (maquettes).
        CanCallStore = mobileMoney && !IsStopped && order.Status != OrderStatus.Delivered && !string.IsNullOrWhiteSpace(order.StorePhone);
        EstimatedDelivery = order.EstimatedDeliveryFrom is { } from && order.EstimatedDeliveryTo is { } to
            && order.Status is not (OrderStatus.Delivered or OrderStatus.DeliveryFailed) && !IsStopped
            ? $"{OrderTexts.Time(from)} – {OrderTexts.Time(to)}"
            : null;

        // 11b : le client n'a pas encore dit où le livrer.
        NeedsAddress = order.CanChangeLocation && order.Delivery.Latitude is null && string.IsNullOrWhiteSpace(order.Delivery.Landmark);

        Steps.Clear();
        foreach (var step in OrderSteps.For(order, storeInDetail: false))
        {
            Steps.Add(step);
        }

        return Task.CompletedTask;
    }

    [RelayCommand]
    private async Task SaveAddressAsync()
    {
        if (!Delivery.Validate())
        {
            return;
        }

        var saved = await SubmitAsync(() => Orders.SetLocationAsync(Reference, Delivery.ToUpdateRequest()), ex =>
        {
            if (ApiErrors.Describe(ex) is { } message && ApiErrors.Code(ex) is "address_out_of_zone")
            {
                Delivery.ShowServerError(message);
                return true;
            }

            return false;
        });

        if (saved is not null)
        {
            await OnOrderLoadedAsync(saved);
        }
    }

    [RelayCommand]
    private async Task CallStoreAsync()
    {
        if (PhoneDialer.Default.IsSupported)
        {
            PhoneDialer.Default.Open(_storePhone);
        }
        else
        {
            await Shell.Current.DisplayAlertAsync("Appeler le magasin", _storePhone, "OK");
        }
    }

    /// <summary>« Commander à nouveau » : mêmes articles dans le panier (s'ils sont encore disponibles).</summary>
    [RelayCommand]
    private async Task ReorderAsync()
    {
        if (Order is not { } order)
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

        await CommunityToolkit.Maui.Alerts.Toast.Make(result.Message).Show();
        if (result.Added > 0)
        {
            Stop();
            await Shell.Current.GoToAsync("//client-cart");
        }
    }

    [RelayCommand]
    private async Task CloseAsync()
    {
        Stop();
        await GoHomeAsync();
    }
}
