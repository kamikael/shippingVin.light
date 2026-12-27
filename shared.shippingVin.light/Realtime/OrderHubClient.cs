using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;

namespace shared.shippingVin.light.Realtime;

/// <summary>
/// Client du hub des commandes (<see cref="HubEvents.HubPath"/>), commun à l'app MAUI et au back-office Blazor.
/// - jeton JWT fourni à chaque (re)connexion (passé dans l'URL pour le WebSocket) ;
/// - reconnexion automatique sans fin après une coupure réseau, puis les commandes suivies sont rejointes à nouveau
///   et <see cref="Reconnected"/> prévient les écrans pour qu'ils relisent l'état actuel ;
/// - les événements sont levés sur le fil de SignalR : à l'appelant de revenir sur son fil d'interface.
/// </summary>
public sealed class OrderHubClient : IAsyncDisposable
{
    private readonly string _hubUrl;
    private readonly Func<Task<string?>> _accessToken;
    private readonly ILogger _logger;
    private readonly IReadOnlyList<TimeSpan> _retryDelays;
    private readonly Func<HttpMessageHandler, HttpMessageHandler>? _handler;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<string> _joined = new(StringComparer.Ordinal);
    private HubConnection? _hub;
    private CancellationTokenSource? _restart;
    private bool _disposed;

    /// <param name="baseUrl">Adresse de l'API (« http://10.0.2.2:5046 »).</param>
    /// <param name="retryDelays">Attentes entre deux essais de reconnexion ; la dernière se répète sans fin.</param>
    public OrderHubClient(
        string baseUrl,
        Func<Task<string?>> accessToken,
        ILogger? logger = null,
        IReadOnlyList<TimeSpan>? retryDelays = null,
        Func<HttpMessageHandler, HttpMessageHandler>? handler = null)
    {
        _hubUrl = baseUrl.TrimEnd('/') + HubEvents.HubPath;
        _accessToken = accessToken;
        _logger = logger ?? NullLogger.Instance;
        _retryDelays = retryDelays is { Count: > 0 } ? retryDelays : DefaultRetryDelays;
        _handler = handler;
    }

    public static readonly IReadOnlyList<TimeSpan> DefaultRetryDelays =
        [TimeSpan.Zero, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    /// <summary>Changement d'état d'une commande (client, magasin, livreur).</summary>
    public event EventHandler<OrderStatusChangedEvent>? StatusChanged;

    /// <summary>Résultat d'un paiement (client).</summary>
    public event EventHandler<PaymentStatusChangedEvent>? PaymentChanged;

    /// <summary>Nouvelle commande à accepter (magasin).</summary>
    public event EventHandler<NewOrderEvent>? NewOrder;

    /// <summary>Mission proposée aux livreurs de la ville.</summary>
    public event EventHandler<MissionOfferedEvent>? MissionOffered;

    /// <summary>Mission prise, expirée ou annulée.</summary>
    public event EventHandler<MissionWithdrawnEvent>? MissionWithdrawn;

    /// <summary>Livreur inscrit, disponible, validé, suspendu… (admin, page A3).</summary>
    public event EventHandler<DriverChangedEvent>? DriverChanged;

    /// <summary>Anomalie de paiement (admin).</summary>
    public event EventHandler<PaymentAlertEvent>? PaymentAlert;

    /// <summary>Reconnecté après une coupure : relire l'état actuel (des événements ont pu être manqués).</summary>
    public event EventHandler? Reconnected;

    public bool IsConnected => _hub?.State == HubConnectionState.Connected;

    /// <summary>Se connecte si besoin ; renvoie false si le serveur est injoignable (un nouvel essai est programmé).</summary>
    public async Task<bool> EnsureConnectedAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _hub ??= Build();
            if (_hub.State != HubConnectionState.Disconnected)
            {
                return true;
            }

            await _hub.StartAsync(cancellationToken);
            await RejoinAsync(cancellationToken);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ObjectDisposedException)
        {
            _logger.LogWarning(ex, "Temps réel injoignable ({HubUrl}) : nouvel essai programmé.", _hubUrl);
            ScheduleRestart();
            return false;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Suit une commande (groupe de la commande). Le serveur vérifie que le compte y a droit, sinon
    /// <see cref="HubException"/>. La commande est rejointe à nouveau après chaque reconnexion.
    /// </summary>
    public async Task JoinOrderAsync(string reference, CancellationToken cancellationToken = default)
    {
        if (!await EnsureConnectedAsync(cancellationToken))
        {
            lock (_joined)
            {
                _joined.Add(reference); // rejointe dès la connexion rétablie
            }

            return;
        }

        await _hub!.InvokeAsync(HubEvents.JoinOrder, reference, cancellationToken);
        lock (_joined)
        {
            _joined.Add(reference);
        }
    }

    public async Task LeaveOrderAsync(string reference, CancellationToken cancellationToken = default)
    {
        lock (_joined)
        {
            _joined.Remove(reference);
        }

        if (IsConnected)
        {
            try
            {
                await _hub!.InvokeAsync(HubEvents.LeaveOrder, reference, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogDebug(ex, "Sortie du groupe de la commande {Reference}", reference);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            _disposed = true;
            _restart?.Cancel();
            if (_hub is not null)
            {
                await _hub.DisposeAsync();
                _hub = null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private HubConnection Build()
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(_hubUrl, options =>
            {
                options.AccessTokenProvider = _accessToken;
                if (_handler is not null)
                {
                    options.HttpMessageHandlerFactory = _handler;
                }
            })
            .WithAutomaticReconnect(new ForeverRetryPolicy(_retryDelays))
            .AddJsonProtocol(options => options.PayloadSerializerOptions.TypeInfoResolverChain.Insert(0, ApiJsonContext.Default))
            .Build();

        hub.On<OrderStatusChangedEvent>(HubEvents.OrderStatusChanged, e => StatusChanged?.Invoke(this, e));
        hub.On<PaymentStatusChangedEvent>(HubEvents.PaymentStatusChanged, e => PaymentChanged?.Invoke(this, e));
        hub.On<NewOrderEvent>(HubEvents.NewOrder, e => NewOrder?.Invoke(this, e));
        hub.On<MissionOfferedEvent>(HubEvents.MissionOffered, e => MissionOffered?.Invoke(this, e));
        hub.On<MissionWithdrawnEvent>(HubEvents.MissionWithdrawn, e => MissionWithdrawn?.Invoke(this, e));
        hub.On<PaymentAlertEvent>(HubEvents.PaymentAlert, e => PaymentAlert?.Invoke(this, e));
        hub.On<DriverChangedEvent>(HubEvents.DriverChanged, e => DriverChanged?.Invoke(this, e));

        hub.Reconnected += async _ =>
        {
            // Nouvelle connexion côté serveur : ses groupes de commande sont à rejoindre de nouveau.
            await RejoinAsync(CancellationToken.None);
            Reconnected?.Invoke(this, EventArgs.Empty);
        };
        hub.Closed += _ =>
        {
            // Reconnexion automatique abandonnée ou serveur arrêté : on relance en arrière-plan.
            ScheduleRestart();
            return Task.CompletedTask;
        };
        return hub;
    }

    private async Task RejoinAsync(CancellationToken cancellationToken)
    {
        string[] references;
        lock (_joined)
        {
            references = [.. _joined];
        }

        foreach (var reference in references)
        {
            try
            {
                await _hub!.InvokeAsync(HubEvents.JoinOrder, reference, cancellationToken);
            }
            catch (HubException ex)
            {
                lock (_joined)
                {
                    _joined.Remove(reference); // plus le droit (ex. compte changé)
                }

                _logger.LogWarning(ex, "Commande {Reference} non rejointe après reconnexion", reference);
            }
        }
    }

    private void ScheduleRestart()
    {
        if (_disposed)
        {
            return;
        }

        _restart?.Cancel();
        var restart = _restart = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            foreach (var delay in Delays())
            {
                await Task.Delay(delay, restart.Token);
                if (restart.IsCancellationRequested || _disposed)
                {
                    return;
                }

                if (await EnsureConnectedAndNotifyAsync(restart.Token))
                {
                    return;
                }
            }
        }, restart.Token);

        IEnumerable<TimeSpan> Delays()
        {
            for (var i = 0; ; i++)
            {
                yield return _retryDelays[Math.Min(i, _retryDelays.Count - 1)] + TimeSpan.FromMilliseconds(200);
            }
        }
    }

    private async Task<bool> EnsureConnectedAndNotifyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _gate.WaitAsync(cancellationToken);
            try
            {
                if (_disposed || _hub is null)
                {
                    return true;
                }

                if (_hub.State != HubConnectionState.Disconnected)
                {
                    return true;
                }

                await _hub.StartAsync(cancellationToken);
                await RejoinAsync(cancellationToken);
            }
            finally
            {
                _gate.Release();
            }

            Reconnected?.Invoke(this, EventArgs.Empty);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Temps réel : reconnexion impossible pour l'instant.");
            return false;
        }
    }

    /// <summary>Réessaie sans fin : 0 s, 2 s, 5 s, 10 s, puis toutes les 30 s.</summary>
    private sealed class ForeverRetryPolicy(IReadOnlyList<TimeSpan> delays) : IRetryPolicy
    {
        public TimeSpan? NextRetryDelay(RetryContext retryContext) =>
            delays[(int)Math.Min(retryContext.PreviousRetryCount, delays.Count - 1)];
    }
}
