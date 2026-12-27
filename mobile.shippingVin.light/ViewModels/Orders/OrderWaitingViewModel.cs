using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Orders;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Orders;

/// <summary>
/// Écran 08b « Validation par le magasin et le livreur » : frise mise à jour en direct, « Total à payer »,
/// « Payer maintenant » actif seulement après l'acceptation du livreur, « Annuler la commande ».
/// Refus ou expiration : message et « Commander ailleurs ».
/// </summary>
public sealed partial class OrderWaitingViewModel(IOrdersApi orders, OrderUpdates updates, IApiErrorPresenter errors)
    : OrderLiveViewModel(orders, updates, errors)
{
    public ObservableCollection<OrderStep> Steps { get; } = [];

    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial string BannerTitle { get; set; } = "";
    [ObservableProperty] public partial string BannerText { get; set; } = "";
    [ObservableProperty] public partial bool IsAccepted { get; set; }
    [ObservableProperty] public partial bool IsStopped { get; set; }
    [ObservableProperty] public partial string TotalText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PayCommand))]
    public partial bool CanPay { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    public partial bool CanCancel { get; set; }

    protected override async Task OnOrderLoadedAsync(OrderResponse order)
    {
        if (OrderTexts.IsInProgress(order.Status))
        {
            // Payée (ou passée au paiement à la livraison) : suivi de la commande.
            Stop();
            await GoToTrackingAsync(order.Reference);
            return;
        }

        Title = $"Commande {order.Reference}";
        Subtitle = $"{order.StoreName} · {OrderTexts.Articles(OrderTexts.ItemCount(order))} · {OrderTexts.PaymentLabel(order.PaymentMethod)}";
        TotalText = $"{Formats.Thousands(order.Total)} FCFA";
        CanPay = order.CanPay;
        CanCancel = order.CanCancel;
        IsStopped = OrderTexts.IsStopped(order.Status);
        IsAccepted = order.Status is OrderStatus.AwaitingPayment or OrderStatus.PaymentReview;

        (BannerTitle, BannerText) = order.Status switch
        {
            OrderStatus.Placed => ("En attente du magasin", "Le magasin vérifie que vos articles sont disponibles."),
            OrderStatus.AcceptedByStore => ("Le magasin a accepté", "Nous cherchons un livreur près du magasin."),
            OrderStatus.AwaitingPayment => ("Votre commande est acceptée", "Le magasin et un livreur sont prêts. Payez pour lancer la préparation."),
            OrderStatus.PaymentReview => ("Paiement en vérification", "Nous vérifions votre paiement. Un conseiller vous contacte si besoin."),
            _ => (OrderTexts.StoppedTitle(order.Status), order.RejectionReason ?? "Rien ne vous a été facturé. Vous pouvez commander dans un autre magasin."),
        };

        Steps.Clear();
        foreach (var step in OrderSteps.For(order, storeInDetail: true))
        {
            Steps.Add(step);
        }
    }

    [RelayCommand(CanExecute = nameof(CanPay))]
    private Task PayAsync() =>
        Shell.Current.GoToAsync($"{Routes.Checkout}?{ReferenceParameter}={Uri.EscapeDataString(Reference)}");

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private async Task CancelAsync()
    {
        var confirm = await Shell.Current.DisplayAlertAsync("Annuler la commande ?",
            "Les articles sont remis en vente. Rien ne vous est facturé.", "Annuler la commande", "Garder");
        if (!confirm)
        {
            return;
        }

        if (await RunAsync(() => Orders.CancelAsync(Reference, new CancelOrderRequest(null))) is not null)
        {
            Stop();
            await GoHomeAsync();
        }
    }

    [RelayCommand]
    private async Task CloseAsync()
    {
        Stop();
        await GoHomeAsync();
    }

    /// <summary>« Commander ailleurs » après un refus ou une expiration.</summary>
    [RelayCommand]
    private async Task OrderElsewhereAsync()
    {
        Stop();
        await Shell.Current.GoToAsync("//client-home"); // les magasins de la ville
    }
}
