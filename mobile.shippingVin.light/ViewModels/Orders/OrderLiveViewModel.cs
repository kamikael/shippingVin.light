using CommunityToolkit.Mvvm.ComponentModel;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Orders;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;

namespace mobile.shippingVin.light.ViewModels.Orders;

/// <summary>
/// Écran qui suit une commande en direct (08b, 10, 11) : temps réel (SignalR) et, par sécurité, relecture régulière
/// de la commande tant que l'écran est affiché. Paramètre de navigation : <see cref="ReferenceParameter"/>.
/// </summary>
public abstract partial class OrderLiveViewModel(IOrdersApi orders, OrderUpdates updates, IApiErrorPresenter errors)
    : ViewModelBase(errors), IQueryAttributable
{
    public const string ReferenceParameter = "reference";

    private CancellationTokenSource? _polling;

    protected IOrdersApi Orders { get; } = orders;

    public string Reference { get; private set; } = "";

    [ObservableProperty] public partial OrderResponse? Order { get; private set; }

    [ObservableProperty] public partial bool IsLoaded { get; private set; }

    /// <summary>Relecture de secours si le temps réel ne passe pas.</summary>
    protected virtual TimeSpan PollInterval => TimeSpan.FromSeconds(15);

    public virtual void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue(ReferenceParameter, out var value) && value?.ToString() is { Length: > 0 } reference)
        {
            Reference = Uri.UnescapeDataString(reference);
        }
    }

    /// <summary>Écran affiché : écoute, lecture, relecture régulière.</summary>
    public async Task StartAsync()
    {
        Stop();
        updates.StatusChanged += OnStatusChanged;
        updates.PaymentChanged += OnPaymentEvent;
        _ = updates.EnsureConnectedAsync();
        await ReloadAsync(quiet: IsLoaded);

        var polling = _polling = new CancellationTokenSource();
        _ = PollAsync(polling.Token);
    }

    /// <summary>Écran quitté.</summary>
    public void Stop()
    {
        updates.StatusChanged -= OnStatusChanged;
        updates.PaymentChanged -= OnPaymentEvent;
        _polling?.Cancel();
        _polling = null;
    }

    public async Task ReloadAsync(bool quiet = false)
    {
        if (Reference.Length == 0)
        {
            return;
        }

        OrderResponse? order;
        if (quiet)
        {
            try
            {
                order = await Orders.GetAsync(Reference);
            }
            catch (Exception ex) when (ApiErrors.IsCancellation(ex) || ApiErrors.Describe(ex) is not null)
            {
                return; // relecture silencieuse : on réessaiera
            }
        }
        else
        {
            order = await RunAsync(() => Orders.GetAsync(Reference));
        }

        if (order is null)
        {
            return;
        }

        Order = order;
        IsLoaded = true;
        await OnOrderLoadedAsync(order);
    }

    /// <summary>« Réessayer » après une erreur de lecture.</summary>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private Task RetryAsync() => ReloadAsync();

    /// <summary>Commande (re)lue : mettre l'écran à jour, ou passer à l'écran suivant.</summary>
    protected abstract Task OnOrderLoadedAsync(OrderResponse order);

    /// <summary>Résultat d'un paiement reçu en direct.</summary>
    protected virtual Task OnPaymentChangedAsync(PaymentStatusChangedEvent payment) => ReloadAsync(quiet: true);

    private async void OnStatusChanged(object? sender, OrderStatusChangedEvent e)
    {
        if (e.Reference == Reference)
        {
            await ReloadAsync(quiet: true);
        }
    }

    private async void OnPaymentEvent(object? sender, PaymentStatusChangedEvent e)
    {
        if (e.Reference == Reference)
        {
            await OnPaymentChangedAsync(e);
        }
    }

    private async Task PollAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(PollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                await MainThread.InvokeOnMainThreadAsync(() => ReloadAsync(quiet: true));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    protected static Task GoToTrackingAsync(string reference) =>
        Shell.Current.GoToAsync($"//client-cart/{Routes.OrderTracking}?{ReferenceParameter}={Uri.EscapeDataString(reference)}");

    protected static Task GoHomeAsync() => Shell.Current.GoToAsync("//client-home");
}
