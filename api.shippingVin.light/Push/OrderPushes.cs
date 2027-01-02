using api.shippingVin.light.Orders;
using api.shippingVin.light.Realtime;
using shared.shippingVin.light.Contracts.Devices;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Push;

/// <summary>
/// Notifications push d'un changement de commande : textes en français, sans donnée sensible (ni nom, ni adresse, ni
/// téléphone, ni montant ; la référence et le nom du magasin seulement), avec le genre et la commande pour ouvrir le bon
/// écran. Client : acceptée, livreur trouvé (« Payez maintenant » en Mobile Money), payée, en route, livrée, non livrée,
/// refusée, expirée, changement de livreur, remboursée. Magasin : nouvelle commande, paiement reçu, livraison échouée,
/// livreur parti. Livreur : nouvelle mission (aussi reproposée après un abandon), commande prête.
/// </summary>
public static class OrderPushes
{
    public static IReadOnlyList<PushRequest> For(OrderChange change)
    {
        var order = change.Order;
        var reference = order.Reference;
        var pushes = new List<PushRequest>();

        void Client(string title, string body) =>
            pushes.Add(PushRequest.ToUser(order.ClientId, new PushMessage(title, body, Data(PushData.ClientOrder, order))));

        void Store(string title, string body) =>
            pushes.Add(PushRequest.ToStore(change.StoreId, new PushMessage(title, body, Data(PushData.StoreOrder, order))));

        if (change.Previous is null)
        {
            Store("Nouvelle commande", $"Commande {reference} à accepter.");
            return pushes;
        }

        void Missions()
        {
            foreach (var driverUserId in change.MissionDriverUserIds ?? [])
            {
                pushes.Add(PushRequest.ToUser(driverUserId,
                    new PushMessage("Nouvelle mission", $"Une commande est à livrer depuis {change.StoreName}.", Data(PushData.Mission, order))));
            }
        }

        switch (change.Kind)
        {
            case OrderChangeKind.DriverAbandoned:
                Client("Changement de livreur", $"Votre livreur ne peut plus livrer la commande {reference}. Nous cherchons un autre livreur.");
                Store("Livreur remplacé", $"Le livreur de la commande {reference} a eu un empêchement : un autre livreur viendra la chercher.");
                Missions();
                return pushes;
            case OrderChangeKind.DriverReplaced:
                Client("Nouveau livreur", $"Un nouveau livreur a pris votre commande {reference}.");
                return pushes;
        }

        if (change.Previous == order.Status)
        {
            return pushes;
        }

        switch (order.Status)
        {
            case OrderStatus.AcceptedByStore:
                Client("Commande acceptée", $"Le magasin a accepté votre commande {reference}. Nous cherchons un livreur.");
                Missions();
                break;
            case OrderStatus.AwaitingPayment:
                Client("Payez maintenant", $"Un livreur a accepté votre commande {reference}. Payez maintenant pour lancer la préparation.");
                break;
            case OrderStatus.Preparing when change.Previous == OrderStatus.AcceptedByStore: // paiement à la livraison
                Client("Livreur trouvé", $"Un livreur a accepté votre commande {reference}. Le magasin la prépare.");
                break;
            case OrderStatus.Paid:
            // Paiement Mobile Money confirmé : la commande passe directement d'« attente du paiement » à « en préparation ».
            case OrderStatus.Preparing when change.Previous is OrderStatus.AwaitingPayment or OrderStatus.PaymentReview
                && order.PaidAt is not null && OrderStateMachine.IsMobileMoney(order.PaymentMethod):
                Client("Paiement confirmé", $"Votre paiement pour la commande {reference} est confirmé.");
                Store("Paiement reçu", $"La commande {reference} est payée : vous pouvez la préparer.");
                break;
            case OrderStatus.ReadyForPickup when order.Driver?.UserId is { } driverUserId:
                pushes.Add(PushRequest.ToUser(driverUserId,
                    new PushMessage("Commande prête", $"La commande {reference} est prête chez {change.StoreName}.", Data(PushData.Mission, order))));
                break;
            case OrderStatus.InDelivery:
                Client("Commande en route", $"Votre commande {reference} est en route.");
                break;
            case OrderStatus.Delivered:
                Client("Commande livrée", $"Votre commande {reference} a été livrée. Merci de votre confiance !");
                break;
            case OrderStatus.DeliveryFailed:
                var refund = order.Payments.Any(p => p.Status == PaymentStatus.RefundPending);
                Client("Livraison impossible", refund
                    ? $"Votre commande {reference} n'a pas pu être livrée. Votre paiement vous sera remboursé."
                    : $"Votre commande {reference} n'a pas pu être livrée.");
                Store("Livraison échouée", $"La commande {reference} n'a pas pu être livrée : le livreur la rapporte au magasin.");
                break;
            case OrderStatus.RejectedByStore:
                Client("Commande refusée", $"Le magasin n'a pas pu accepter votre commande {reference}. Vous pouvez commander ailleurs.");
                break;
            case OrderStatus.Expired:
                Client("Commande expirée", $"Votre commande {reference} n'a pas été confirmée à temps. Vous pouvez commander ailleurs.");
                break;
        }

        return pushes;
    }

    private static Dictionary<string, string> Data(string type, Order order) => new()
    {
        [PushData.Type] = type,
        [PushData.OrderId] = order.Id.ToString(),
        [PushData.Reference] = order.Reference,
        [PushData.Status] = order.Status.ToString(),
        [PushData.PaymentMethod] = order.PaymentMethod.ToString(),
    };
}

/// <summary>Changements de commande → notifications push (mises en file, envoyées en tâche de fond).</summary>
public sealed class PushOrderNotifier(IPushService push, ILogger<PushOrderNotifier> logger) : IOrderNotifier
{
    public async Task NotifyAsync(OrderChange change, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var request in OrderPushes.For(change))
            {
                await push.SendAsync(request);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Notifications push non programmées pour la commande {CommandeId}", change.Order.Reference);
        }
    }

    // Résultat de paiement : déjà couvert par le passage à « Payée » (NotifyAsync).
    /// <summary>Remboursement marqué fait par un admin : le client est prévenu (les autres résultats suivent la commande).</summary>
    public async Task NotifyPaymentAsync(Guid clientId, PaymentStatusChangedEvent payment, CancellationToken cancellationToken)
    {
        if (payment.Status != PaymentStatus.Refunded)
        {
            return;
        }

        try
        {
            await push.SendAsync(PushRequest.ToUser(clientId, new PushMessage("Remboursement effectué",
                $"Le paiement de votre commande {payment.Reference} vous a été remboursé.",
                new Dictionary<string, string> { [PushData.Type] = PushData.ClientOrder, [PushData.Reference] = payment.Reference })));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Notification de remboursement non programmée pour la commande {CommandeId}", payment.Reference);
        }
    }

    public Task AlertAdminsAsync(PaymentAlertEvent alert, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>Temps réel (SignalR, app ouverte) puis notifications push (app fermée).</summary>
public sealed class CompositeOrderNotifier(params IOrderNotifier[] notifiers) : IOrderNotifier
{
    public async Task NotifyAsync(OrderChange change, CancellationToken cancellationToken)
    {
        foreach (var notifier in notifiers)
        {
            await notifier.NotifyAsync(change, cancellationToken);
        }
    }

    public async Task NotifyPaymentAsync(Guid clientId, PaymentStatusChangedEvent payment, CancellationToken cancellationToken)
    {
        foreach (var notifier in notifiers)
        {
            await notifier.NotifyPaymentAsync(clientId, payment, cancellationToken);
        }
    }

    public async Task AlertAdminsAsync(PaymentAlertEvent alert, CancellationToken cancellationToken)
    {
        foreach (var notifier in notifiers)
        {
            await notifier.AlertAdminsAsync(alert, cancellationToken);
        }
    }
}
