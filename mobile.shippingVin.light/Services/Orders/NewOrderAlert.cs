using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services.Auth;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.Services.Orders;

/// <summary>
/// Espace magasin, tant que l'app est ouverte : son et vibration à chaque nouvelle commande, et nombre de commandes
/// à accepter (onglet « Commandes (3) »), tenu à jour en direct. App fermée : notification push (SHIP-64).
/// </summary>
public sealed class NewOrderAlert(OrderUpdates updates, IStoreOrdersApi storeOrders, ILogger<NewOrderAlert> logger) : ISignOutCleanup
{
    private bool _started;

    public int NewCount { get; private set; }

    public event EventHandler? Changed;

    /// <summary>À l'ouverture de l'espace magasin.</summary>
    public async Task StartAsync()
    {
        if (!_started)
        {
            _started = true;
            updates.NewOrder += OnNewOrder;
            updates.StatusChanged += OnStatusChanged;
            updates.Reconnected += OnReconnected;
            AppLifecycle.Resumed += OnReconnected;
        }

        await updates.EnsureConnectedAsync();
        await RefreshAsync();
    }

    public Task CleanAsync()
    {
        updates.NewOrder -= OnNewOrder;
        updates.StatusChanged -= OnStatusChanged;
        updates.Reconnected -= OnReconnected;
        AppLifecycle.Resumed -= OnReconnected;
        _started = false;
        NewCount = 0;
        return Task.CompletedTask;
    }

    public async Task RefreshAsync()
    {
        try
        {
            var list = await storeOrders.GetOrdersAsync(StoreOrderTab.New);
            SetCount(list.NewCount);
        }
        catch (Exception ex) when (ApiErrors.IsCancellation(ex) || ApiErrors.Describe(ex) is not null)
        {
            logger.LogDebug(ex, "Compteur des nouvelles commandes non mis à jour");
        }
    }

    private async void OnNewOrder(object? sender, NewOrderEvent e)
    {
        Ring();
        SetCount(NewCount + 1);
        await RefreshAsync();
    }

    private async void OnStatusChanged(object? sender, OrderStatusChangedEvent e) => await RefreshAsync();

    private async void OnReconnected(object? sender, EventArgs e) => await RefreshAsync();

    private void SetCount(int count)
    {
        if (count != NewCount)
        {
            NewCount = count;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Son de notification du téléphone + vibration.</summary>
    private void Ring()
    {
        try
        {
            if (Vibration.Default.IsSupported)
            {
                Vibration.Default.Vibrate(TimeSpan.FromMilliseconds(600));
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Vibration impossible");
        }

        try
        {
#if ANDROID
            var uri = Android.Media.RingtoneManager.GetDefaultUri(Android.Media.RingtoneType.Notification);
            Android.Media.RingtoneManager.GetRingtone(Platform.AppContext, uri)?.Play();
#elif IOS || MACCATALYST
            new AudioToolbox.SystemSound(1007).PlaySystemSound();
#endif
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Son de nouvelle commande impossible");
        }
    }
}
