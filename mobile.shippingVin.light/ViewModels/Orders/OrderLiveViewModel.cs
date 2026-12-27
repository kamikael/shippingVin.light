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
        AppLifecycle.Resumed += OnResumed;
        updates.Reconnected += OnReconnected;
        _ = updates.JoinOrderAsync(Reference);
        await ReloadAsync(quiet: IsLoaded);

        var polling = _polling = new CancellationTokenSource();
        _ = PollAsync(polling.Token);
    }

    /// <summary>Écran quitté.</summary>
    public void Stop()
    {
        updates.StatusChanged -= OnStatusChanged;
        updates.PaymentChanged -= OnPaymentEvent;
        AppLifecycle.Resumed -= OnResumed;
        updates.Reconnected -= OnReconnected;
        if (Reference.Length > 0)
        {
            _ = updates.LeaveOrderAsync(Reference);
        }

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

    /// <summary>Retour dans l'app : la connexion temps réel a pu tomber pendant la veille.</summary>
    private async void OnResumed(object? sender, EventArgs e)
    {
        _ = updates.EnsureConnectedAsync();
        await MainThread.InvokeOnMainThreadAsync(() => ReloadAsync(quiet: true));
    }

    /// <summary>Reconnecté après une coupure réseau : des changements ont pu être manqués, on relit l'état actuel.</summary>
    private async void OnReconnected(object? sender, EventArgs e) => await ReloadAsync(quiet: true);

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

    /// <summary>Suivi (écran 11), en remplaçant les écrans de commande empilés dans l'onglet courant (Panier ou Commandes).</summary>
    protected static Task GoToTrackingAsync(string reference) =>
        Shell.Current.GoToAsync($"//{CurrentTab()}/{Routes.OrderTracking}?{ReferenceParameter}={Uri.EscapeDataString(reference)}");

    private static string CurrentTab()
    {
        var segments = Shell.Current.CurrentState.Location.OriginalString.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.FirstOrDefault(s => s is "client-cart" or "client-orders") ?? "client-cart";
    }

    /// <summary>Fermer : retour à « Mes commandes » si on en vient, sinon à l'accueil.</summary>
    protected static Task GoHomeAsync() =>
        Shell.Current.GoToAsync(CurrentTab() == "client-orders" ? "//client-orders" : "//client-home");
}
