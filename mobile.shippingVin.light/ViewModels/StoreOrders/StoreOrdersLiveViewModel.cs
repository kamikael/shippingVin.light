using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Orders;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.StoreOrders;

/// <summary>
/// Base des écrans de commandes du magasin (accueil, onglets, détail) : actions accepter / refuser (motif obligatoire)
/// / marquer comme prête, et mise à jour en direct (nouvelle commande, changement d'état, reconnexion, retour dans l'app),
/// avec une relecture de secours toutes les 15 s.
/// </summary>
public abstract partial class StoreOrdersLiveViewModel(
    IStoreOrdersApi storeOrders,
    OrderUpdates updates,
    NewOrderAlert alert,
    TimeProvider time,
    IApiErrorPresenter errors) : ViewModelBase(errors)
{
    private CancellationTokenSource? _polling;

    protected IStoreOrdersApi StoreOrders { get; } = storeOrders;

    protected TimeProvider Time { get; } = time;

    public async Task AppearAsync()
    {
        Disappear();
        updates.NewOrder += OnNewOrder;
        updates.StatusChanged += OnStatusChanged;
        updates.Reconnected += OnChanged;
        AppLifecycle.Resumed += OnChanged;
        _ = updates.EnsureConnectedAsync();
        await LoadAsync(quiet: false);

        var polling = _polling = new CancellationTokenSource();
        _ = PollAsync(polling.Token);
    }

    public void Disappear()
    {
        updates.NewOrder -= OnNewOrder;
        updates.StatusChanged -= OnStatusChanged;
        updates.Reconnected -= OnChanged;
        AppLifecycle.Resumed -= OnChanged;
        _polling?.Cancel();
        _polling = null;
    }

    /// <summary>Recharge l'écran (<paramref name="quiet"/> : sans message d'erreur ni indicateur).</summary>
    protected abstract Task LoadAsync(bool quiet);

    [RelayCommand]
    private Task RetryAsync() => LoadAsync(quiet: false);

    [RelayCommand]
    private Task OpenAsync(StoreOrderItem item) =>
        Shell.Current.GoToAsync($"{Routes.StoreOrderDetail}?{StoreOrderDetailViewModel.ReferenceParameter}={Uri.EscapeDataString(item.Reference)}");

    [RelayCommand]
    private async Task AcceptAsync(StoreOrderItem item)
    {
        if (await AcceptOrderAsync(item.Reference))
        {
            await LoadAsync(quiet: true);
        }
    }

    [RelayCommand]
    private async Task RejectAsync(StoreOrderItem item)
    {
        var choice = await AskRejectionAsync();
        if (choice is { } c && await RejectOrderAsync(item.Reference, c.Reason, c.Details))
        {
            await LoadAsync(quiet: true);
        }
    }

    [RelayCommand]
    private async Task MarkReadyAsync(StoreOrderItem item)
    {
        if (await MarkOrderReadyAsync(item.Reference))
        {
            await LoadAsync(quiet: true);
        }
    }

    protected async Task<bool> AcceptOrderAsync(string reference)
    {
        var done = await RunAsync(() => StoreOrders.AcceptOrderAsync(reference));
        if (done)
        {
            await Toast.Make($"{reference} acceptée : nous cherchons un livreur.").Show();
            await alert.RefreshAsync();
        }

        return done;
    }

    protected async Task<bool> RejectOrderAsync(string reference, OrderRejectionReason reason, string? details)
    {
        var done = await RunAsync(() => StoreOrders.RejectOrderAsync(reference, new RejectOrderRequest(reason, details)));
        if (done)
        {
            await Toast.Make($"{reference} refusée : le client est prévenu.").Show();
            await alert.RefreshAsync();
        }

        return done;
    }

    protected async Task<bool> MarkOrderReadyAsync(string reference)
    {
        var done = await RunAsync(() => StoreOrders.MarkReadyAsync(reference));
        if (done)
        {
            await Toast.Make($"{reference} prête : le livreur est prévenu.").Show();
        }

        return done;
    }

    /// <summary>Motif obligatoire parmi la liste ; « Autre motif » demande une précision. Null si le magasin renonce.</summary>
    protected static async Task<(OrderRejectionReason Reason, string? Details)?> AskRejectionAsync()
    {
        var labels = StoreOrderTexts.RejectionReasons.Select(r => r.Label).ToArray();
        var picked = await Shell.Current.DisplayActionSheetAsync("Motif du refus", "Annuler", null, labels);
        var reason = StoreOrderTexts.RejectionReasons.FirstOrDefault(r => r.Label == picked);
        if (reason.Label is null)
        {
            return null;
        }

        return await WithDetailsAsync(reason.Reason);
    }

    protected static async Task<(OrderRejectionReason Reason, string? Details)?> WithDetailsAsync(OrderRejectionReason reason)
    {
        if (reason != OrderRejectionReason.Other)
        {
            return (reason, null);
        }

        var details = await Shell.Current.DisplayPromptAsync("Autre motif", "Expliquez au client pourquoi vous refusez.",
            "Refuser", "Annuler", maxLength: OrderLimits.RejectDetailsMaxLength);
        return string.IsNullOrWhiteSpace(details) ? null : (reason, details.Trim());
    }

    private async void OnNewOrder(object? sender, NewOrderEvent e) => await LoadAsync(quiet: true);

    private async void OnStatusChanged(object? sender, OrderStatusChangedEvent e) => await LoadAsync(quiet: true);

    private async void OnChanged(object? sender, EventArgs e) => await MainThread.InvokeOnMainThreadAsync(() => LoadAsync(quiet: true));

    private async Task PollAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                await MainThread.InvokeOnMainThreadAsync(() => LoadAsync(quiet: true));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Appel silencieux (relecture en direct) : null en cas d'erreur, sans message.</summary>
    protected static async Task<T?> QuietAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (Exception ex) when (ApiErrors.IsCancellation(ex) || ApiErrors.Describe(ex) is not null)
        {
            return default;
        }
    }
}
