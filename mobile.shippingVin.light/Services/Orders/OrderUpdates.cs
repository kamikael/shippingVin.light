using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Configuration;
using mobile.shippingVin.light.Services.Auth;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;

namespace mobile.shippingVin.light.Services.Orders;

/// <summary>
/// Temps réel des commandes (hub SignalR <see cref="HubEvents.HubPath"/>) : changements d'état et résultats de
/// paiement envoyés par le serveur (écrans 08b, 10, 11). Les événements arrivent sur le fil de l'interface.
/// Si la connexion échoue (réseau, serveur), les écrans relisent aussi la commande régulièrement : rien n'est perdu.
/// </summary>
public sealed class OrderUpdates(AuthSession session, ILogger<OrderUpdates> logger) : ISignOutCleanup
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private HubConnection? _hub;

    public event EventHandler<OrderStatusChangedEvent>? StatusChanged;

    public event EventHandler<PaymentStatusChangedEvent>? PaymentChanged;

    /// <summary>Se connecte si besoin. Ne lève jamais d'exception : en cas d'échec, les écrans relisent la commande.</summary>
    public async Task EnsureConnectedAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_hub is { State: HubConnectionState.Connected or HubConnectionState.Connecting or HubConnectionState.Reconnecting })
            {
                return;
            }

            _hub ??= Build();
            await _hub.StartAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Temps réel indisponible : les écrans de commande se mettront à jour en relisant la commande.");
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task CleanAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_hub is not null)
            {
                await _hub.DisposeAsync(); // nouveau compte : nouvelle connexion avec son jeton
                _hub = null;
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Fermeture du temps réel");
        }
        finally
        {
            _gate.Release();
        }
    }

    private HubConnection Build()
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(ApiConfiguration.BaseUrl.TrimEnd('/') + HubEvents.HubPath,
                options => options.AccessTokenProvider = () => session.GetAccessTokenAsync(CancellationToken.None))
            .WithAutomaticReconnect()
            .AddJsonProtocol(options => options.PayloadSerializerOptions.TypeInfoResolverChain.Insert(0, ApiJsonContext.Default))
            .Build();

        hub.On<OrderStatusChangedEvent>(HubEvents.OrderStatusChanged,
            e => MainThread.BeginInvokeOnMainThread(() => StatusChanged?.Invoke(this, e)));
        hub.On<PaymentStatusChangedEvent>(HubEvents.PaymentStatusChanged,
            e => MainThread.BeginInvokeOnMainThread(() => PaymentChanged?.Invoke(this, e)));
        return hub;
    }
}
