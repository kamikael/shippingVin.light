using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Orders;
using mobile.shippingVin.light.ViewModels.Orders;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.StoreOrders;

/// <summary>Article du détail : « 2 × Blonde des Monts », « En stock : 24 », montant.</summary>
public sealed record StoreOrderLineItem(string Title, string Stock, string Amount);

/// <summary>Motif de refus proposé (bouton radio).</summary>
public sealed partial class RejectionChoice(OrderRejectionReason reason, string label) : ObservableObject
{
    public OrderRejectionReason Reason { get; } = reason;
    public string Label { get; } = label;

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>
/// « Détail d'une commande » (magasin) : référence, heure, client et ville, statut, paiement, articles avec le stock,
/// montant, « Pour vous, après commission », consigne, motif de refus obligatoire, Refuser / Accepter, Marquer comme prête.
/// </summary>
public sealed partial class StoreOrderDetailViewModel(
    IStoreOrdersApi storeOrders,
    OrderUpdates updates,
    NewOrderAlert alert,
    TimeProvider time,
    IApiErrorPresenter errors) : StoreOrdersLiveViewModel(storeOrders, updates, alert, time, errors), IQueryAttributable
{
    public const string ReferenceParameter = "reference";

    private string _reference = "";

    public ObservableCollection<StoreOrderLineItem> Lines { get; } = [];

    public ObservableCollection<RejectionChoice> Reasons { get; } =
        new(StoreOrderTexts.RejectionReasons.Select(r => new RejectionChoice(r.Reason, r.Label)));

    [ObservableProperty] public partial bool IsLoaded { get; set; }
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial string Payment { get; set; } = "";
    [ObservableProperty] public partial bool IsCash { get; set; }
    [ObservableProperty] public partial string Amount { get; set; } = "";
    [ObservableProperty] public partial string Net { get; set; } = "";
    [ObservableProperty] public partial string Instruction { get; set; } = "";
    [ObservableProperty] public partial string? RejectionReason { get; set; }
    [ObservableProperty] public partial bool CanDecide { get; set; }
    [ObservableProperty] public partial bool CanMarkReady { get; set; }
    [ObservableProperty] public partial string? ReasonError { get; set; }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue(ReferenceParameter, out var value) && value?.ToString() is { Length: > 0 } reference)
        {
            _reference = Uri.UnescapeDataString(reference);
        }
    }

    protected override async Task LoadAsync(bool quiet)
    {
        var detail = quiet ? await QuietAsync(() => StoreOrders.GetOrderAsync(_reference)) : await RunAsync(() => StoreOrders.GetOrderAsync(_reference));
        if (detail is null)
        {
            return;
        }

        var o = detail.Order;
        Title = $"Commande {o.Reference}";
        Subtitle = $"Reçue à {OrderTexts.Time(o.CreatedAt)} · {detail.ClientName}, {detail.CityName}";
        Status = StoreOrderTexts.Status(o.Status);
        Payment = StoreOrderTexts.Payment(o.PaymentMethod);
        IsCash = !OrderTexts.IsMobileMoney(o.PaymentMethod);
        Amount = StoreOrderTexts.Amount(o.Amount);
        Net = StoreOrderTexts.Amount(o.NetAmount);
        Instruction = StoreOrderTexts.Instruction(o);
        RejectionReason = detail.RejectionReason is null ? null : $"Motif du refus : {detail.RejectionReason}";
        CanDecide = detail.CanAccept && detail.CanReject;
        CanMarkReady = detail.CanMarkReady;

        Lines.Clear();
        foreach (var line in o.Lines)
        {
            Lines.Add(new StoreOrderLineItem($"{line.Quantity} × {line.ProductName}",
                line.Stock is { } stock ? $"En stock : {stock}" : "", StoreOrderTexts.Amount(line.LineTotal)));
        }

        IsLoaded = true;
    }

    [RelayCommand]
    private void SelectReason(RejectionChoice choice)
    {
        foreach (var r in Reasons)
        {
            r.IsSelected = ReferenceEquals(r, choice);
        }

        ReasonError = null;
    }

    [RelayCommand]
    private async Task ConfirmAcceptAsync()
    {
        if (await AcceptOrderAsync(_reference))
        {
            await LoadAsync(quiet: true);
        }
    }

    /// <summary>Refus : motif obligatoire parmi la liste.</summary>
    [RelayCommand]
    private async Task ConfirmRejectAsync()
    {
        if (Reasons.FirstOrDefault(r => r.IsSelected) is not { } choice)
        {
            ReasonError = "Choisissez le motif du refus : il est envoyé au client.";
            return;
        }

        var reason = await WithDetailsAsync(choice.Reason);
        if (reason is { } r && await RejectOrderAsync(_reference, r.Reason, r.Details))
        {
            await LoadAsync(quiet: true);
        }
    }

    [RelayCommand]
    private async Task ConfirmReadyAsync()
    {
        if (await MarkOrderReadyAsync(_reference))
        {
            await LoadAsync(quiet: true);
        }
    }

    [RelayCommand]
    private Task BackToOrdersAsync() => Shell.Current.GoToAsync("//store-orders");
}
