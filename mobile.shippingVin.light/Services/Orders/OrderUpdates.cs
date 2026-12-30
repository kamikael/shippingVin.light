using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Configuration;
using mobile.shippingVin.light.Services.Auth;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Realtime;

namespace mobile.shippingVin.light.Services.Orders;

/// <summary>
/// Temps réel des commandes dans l'app : <see cref="OrderHubClient"/> (projet shared) avec le jeton de la session,
/// événements renvoyés sur le fil de l'interface. Reconnexion automatique après une coupure réseau ; les écrans
/// relisent alors la commande (<see cref="Reconnected"/>). Nouvelle connexion à chaque compte.
/// </summary>
public sealed class OrderUpdates(AuthSession session, ILoggerFactory loggers) : ISignOutCleanup
{
    private readonly Lock _gate = new();
    private OrderHubClient? _client;

    public event EventHandler<OrderStatusChangedEvent>? StatusChanged;

    public event EventHandler<PaymentStatusChangedEvent>? PaymentChanged;

    public event EventHandler? Reconnected;

    /// <summary>Nouvelle commande à accepter (magasin).</summary>
    public event EventHandler<NewOrderEvent>? NewOrder;

    /// <summary>Mission proposée aux livreurs disponibles de la ville.</summary>
    public event EventHandler<MissionOfferedEvent>? MissionOffered;

    /// <summary>Mission prise par un autre livreur, expirée ou annulée : à retirer de la liste.</summary>
    public event EventHandler<MissionWithdrawnEvent>? MissionWithdrawn;

    /// <summary>Connecté au temps réel (« En direct »).</summary>
    public bool IsConnected => _client?.IsConnected == true;

    /// <summary>Se connecte si besoin. Ne lève jamais d'exception : en cas d'échec, les écrans relisent la commande.</summary>
    public Task EnsureConnectedAsync() => Client().EnsureConnectedAsync();

    /// <summary>Suit une commande (groupe de la commande, droit vérifié par le serveur).</summary>
    public async Task JoinOrderAsync(string reference)
    {
        try
        {
            await Client().JoinOrderAsync(reference);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            loggers.CreateLogger<OrderUpdates>().LogWarning(ex, "Suivi en direct de la commande {Reference} impossible", reference);
        }
    }

    public Task LeaveOrderAsync(string reference) => Client().LeaveOrderAsync(reference);

    public async Task CleanAsync()
    {
        OrderHubClient? client;
        lock (_gate)
        {
            client = _client;
            _client = null;
        }

        if (client is not null)
        {
            await client.DisposeAsync(); // nouveau compte : nouvelle connexion avec son jeton
        }
    }

    private OrderHubClient Client()
    {
        lock (_gate)
        {
            if (_client is not null)
            {
                return _client;
            }

            var client = new OrderHubClient(ApiConfiguration.BaseUrl, () => session.GetAccessTokenAsync(CancellationToken.None),
                loggers.CreateLogger<OrderHubClient>());
            client.StatusChanged += (_, e) => MainThread.BeginInvokeOnMainThread(() => StatusChanged?.Invoke(this, e));
            client.PaymentChanged += (_, e) => MainThread.BeginInvokeOnMainThread(() => PaymentChanged?.Invoke(this, e));
            client.NewOrder += (_, e) => MainThread.BeginInvokeOnMainThread(() => NewOrder?.Invoke(this, e));
            client.MissionOffered += (_, e) => MainThread.BeginInvokeOnMainThread(() => MissionOffered?.Invoke(this, e));
            client.MissionWithdrawn += (_, e) => MainThread.BeginInvokeOnMainThread(() => MissionWithdrawn?.Invoke(this, e));
            client.Reconnected += (_, _) => MainThread.BeginInvokeOnMainThread(() => Reconnected?.Invoke(this, EventArgs.Empty));
            return _client = client;
        }
    }
}
