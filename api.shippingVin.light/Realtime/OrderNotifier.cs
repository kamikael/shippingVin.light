using api.shippingVin.light.Orders;
using Microsoft.AspNetCore.SignalR;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Realtime;

/// <summary>Une commande vient de changer : qui prévenir et quoi leur dire.</summary>
/// <param name="Previous">État précédent ; null pour une nouvelle commande.</param>
/// <param name="Reason">Motif à montrer au client (refus, délai dépassé…).</param>
public sealed record OrderChange(
    Order Order,
    OrderStatus? Previous,
    string? Reason,
    Guid StoreId,
    string StoreName,
    string StoreAddress,
    Guid CityId,
    DateTime ChangedAt,
    IReadOnlyList<Guid>? MissionDriverUserIds = null,
    OrderChangeKind Kind = OrderChangeKind.Status);

/// <summary>Ce qui a changé : l'état de la commande, ou seulement son livreur (l'état reste le même).</summary>
public enum OrderChangeKind
{
    Status,

    /// <summary>Le livreur a abandonné avant la récupération : mission reproposée aux livreurs de la ville.</summary>
    DriverAbandoned,

    /// <summary>Un autre livreur a repris la mission reproposée.</summary>
    DriverReplaced,
}

/// <summary>
/// Diffuse les changements de commande (écran 08b, magasin, livreurs). Une erreur de diffusion ne doit jamais
/// annuler la commande : elle est journalisée et ignorée (le client recharge la commande à la reconnexion).
/// Notifications push : SHIP-64.
/// </summary>
public interface IOrderNotifier
{
    Task NotifyAsync(OrderChange change, CancellationToken cancellationToken);

    /// <summary>Résultat d'un paiement, pour le client (écran 10).</summary>
    Task NotifyPaymentAsync(Guid clientId, PaymentStatusChangedEvent payment, CancellationToken cancellationToken);

    /// <summary>Anomalie de paiement : administrateurs connectés.</summary>
    Task AlertAdminsAsync(PaymentAlertEvent alert, CancellationToken cancellationToken);
}

public sealed class SignalROrderNotifier(IHubContext<OrdersHub> hub, ILogger<SignalROrderNotifier> logger) : IOrderNotifier
{
    public async Task NotifyPaymentAsync(Guid clientId, PaymentStatusChangedEvent payment, CancellationToken cancellationToken)
    {
        await SafeSendAsync(HubEvents.Groups.Order(payment.Reference), HubEvents.PaymentStatusChanged, payment, payment.Reference, cancellationToken);
        await SafeSendAsync(HubEvents.Groups.User(clientId), HubEvents.PaymentStatusChanged, payment, payment.Reference, cancellationToken);
        await SafeSendAsync(HubEvents.Groups.Admins, HubEvents.PaymentStatusChanged, payment, payment.Reference, cancellationToken);
    }

    public Task AlertAdminsAsync(PaymentAlertEvent alert, CancellationToken cancellationToken) =>
        SafeSendAsync(HubEvents.Groups.Admins, HubEvents.PaymentAlert, alert, alert.Reference, cancellationToken);

    private async Task SafeSendAsync(string group, string method, object payload, string reference, CancellationToken cancellationToken)
    {
        try
        {
            await hub.Clients.Group(group).SendAsync(method, payload, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Diffusion temps réel impossible pour la commande {CommandeId}", reference);
        }
    }

    public async Task NotifyAsync(OrderChange change, CancellationToken cancellationToken)
    {
        try
        {
            var order = change.Order;
            var store = hub.Clients.Group(HubEvents.Groups.Store(change.StoreId));

            var admins = hub.Clients.Group(HubEvents.Groups.Admins); // page A4, mise à jour en direct
            if (change.Previous is null)
            {
                var created = new NewOrderEvent(order.Reference, order.Total, order.ItemCount, order.PaymentMethod, order.CreatedAt);
                await store.SendAsync(HubEvents.NewOrder, created, cancellationToken);
                await admins.SendAsync(HubEvents.NewOrder, created, cancellationToken);
                return;
            }

            var statusChanged = OrderEvents.StatusChanged(change);
            // Écran de suivi (groupe de la commande) et « Mes commandes » du client (son groupe utilisateur).
            await hub.Clients.Group(HubEvents.Groups.Order(order.Reference)).SendAsync(HubEvents.OrderStatusChanged, statusChanged, cancellationToken);
            await hub.Clients.Group(HubEvents.Groups.User(order.ClientId)).SendAsync(HubEvents.OrderStatusChanged, statusChanged, cancellationToken);
            await store.SendAsync(HubEvents.OrderStatusChanged, statusChanged, cancellationToken);
            await admins.SendAsync(HubEvents.OrderStatusChanged, statusChanged, cancellationToken);
            if (order.Driver?.UserId is { } driverUserId)
            {
                await hub.Clients.Group(HubEvents.Groups.User(driverUserId)).SendAsync(HubEvents.OrderStatusChanged, statusChanged, cancellationToken);
            }

            // Livreurs validés et disponibles de la ville (calculés par OrderService) : chacun par son groupe utilisateur.
            var drivers = hub.Clients.Groups((change.MissionDriverUserIds ?? []).Select(HubEvents.Groups.User).ToList());
            if (change.Kind == OrderChangeKind.DriverAbandoned
                || (change.Kind == OrderChangeKind.Status && order.Status == OrderStatus.AcceptedByStore && change.Previous != OrderStatus.AcceptedByStore))
            {
                await drivers.SendAsync(HubEvents.MissionOffered,
                    new MissionOfferedEvent(order.Reference, change.StoreId, change.StoreName, change.StoreAddress, order.DeliveryFee,
                        OrderStateMachine.CashToCollect(order)),
                    cancellationToken);
            }
            else if (change.Kind == OrderChangeKind.DriverReplaced
                || (change.Previous == OrderStatus.AcceptedByStore && order.Status != OrderStatus.AcceptedByStore))
            {
                await drivers.SendAsync(HubEvents.MissionWithdrawn, new MissionWithdrawnEvent(order.Reference), cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Diffusion temps réel impossible pour la commande {CommandeId}", change.Order.Reference);
        }
    }
}

public static class OrderEvents
{
    /// <summary>Après un refus ou une expiration (paiement non fait compris) : proposer « Commander ailleurs ».</summary>
    public static bool SuggestsOrderElsewhere(OrderChange change) =>
        change.Order.Status is OrderStatus.RejectedByStore or OrderStatus.Expired
        || (change.Order.Status == OrderStatus.Cancelled && change.Reason == OrderService.PaymentTimeoutReason);

    public static OrderStatusChangedEvent StatusChanged(OrderChange change) => new(
        change.Order.Reference,
        change.Order.Status,
        change.Order.PaymentMethod,
        change.Reason,
        OrderStateMachine.CanPay(change.Order.Status),
        SuggestsOrderElsewhere(change),
        change.ChangedAt);
}
