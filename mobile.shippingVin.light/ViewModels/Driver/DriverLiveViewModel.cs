using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Driver;
using mobile.shippingVin.light.Services.Orders;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;

namespace mobile.shippingVin.light.ViewModels.Driver;

/// <summary>
/// Base des écrans du livreur : mise à jour en direct (mission proposée ou retirée, changement d'état, reconnexion, retour
/// dans l'app) et relecture de secours toutes les 15 s. Renvoie aussi les remises et échecs gardés hors réseau
/// (<see cref="MissionOutbox"/>).
/// </summary>
public abstract class DriverLiveViewModel(IDriverSpaceApi driverSpace, OrderUpdates updates, MissionOutbox outbox, IApiErrorPresenter errors)
    : ViewModelBase(errors)
{
    private CancellationTokenSource? _polling;

    protected IDriverSpaceApi DriverSpace { get; } = driverSpace;

    protected MissionOutbox Outbox { get; } = outbox;

    public async Task AppearAsync()
    {
        Disappear();
        updates.MissionOffered += OnMissionOffered;
        updates.MissionWithdrawn += OnMissionWithdrawn;
        updates.StatusChanged += OnStatusChanged;
        updates.Reconnected += OnChanged;
        AppLifecycle.Resumed += OnChanged;
        outbox.Changed += OnChanged;
        outbox.Start();
        _ = updates.EnsureConnectedAsync();
        _ = outbox.FlushAsync();
        await LoadAsync(quiet: false);

        var polling = _polling = new CancellationTokenSource();
        _ = PollAsync(polling.Token);
    }

    public void Disappear()
    {
        updates.MissionOffered -= OnMissionOffered;
        updates.MissionWithdrawn -= OnMissionWithdrawn;
        updates.StatusChanged -= OnStatusChanged;
        updates.Reconnected -= OnChanged;
        AppLifecycle.Resumed -= OnChanged;
        outbox.Changed -= OnChanged;
        _polling?.Cancel();
        _polling = null;
    }

    /// <summary>Recharge l'écran (<paramref name="quiet"/> : sans message d'erreur ni indicateur).</summary>
    protected abstract Task LoadAsync(bool quiet);

    /// <summary>Mission prise par un autre livreur (ou annulée) : à retirer tout de suite, sans attendre la relecture.</summary>
    protected virtual Task OnWithdrawnAsync(string reference) => LoadAsync(quiet: true);

    protected virtual Task OnOrderChangedAsync(string reference) => LoadAsync(quiet: true);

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

    private async void OnMissionOffered(object? sender, MissionOfferedEvent e) => await LoadAsync(quiet: true);

    private async void OnMissionWithdrawn(object? sender, MissionWithdrawnEvent e) => await OnWithdrawnAsync(e.Reference);

    private async void OnStatusChanged(object? sender, OrderStatusChangedEvent e) => await OnOrderChangedAsync(e.Reference);

    private async void OnChanged(object? sender, EventArgs e) => await MainThread.InvokeOnMainThreadAsync(() => LoadAsync(quiet: true));

    private async Task PollAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                await outbox.FlushAsync(); // serveur de nouveau joignable sans changement de réseau
                await MainThread.InvokeOnMainThreadAsync(() => LoadAsync(quiet: true));
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
