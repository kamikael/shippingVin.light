using api.shippingVin.light.Errors;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

/// <summary>
/// Transitions autorisées d'une commande. Toute autre transition est refusée (409 « invalid_transition »).
///
///   Placed ─► AcceptedByStore ─► AwaitingPayment ─► Paid ─► Preparing ─► (ReadyForPickup) ─► InDelivery ─► Delivered   (Mobile Money)
///                            └─────────────────────────────► Preparing                              (paiement à la livraison)
///
/// Sorties : Placed → RejectedByStore ; Placed / AcceptedByStore / AwaitingPayment → Cancelled ou Expired
/// (avant paiement) ; InDelivery → DeliveryFailed. Les états finaux n'ont aucune sortie.
/// Montant reçu différent du total : AwaitingPayment → PaymentReview (bloquée), puis Paid ou Cancelled par un admin.
/// La route dépend du moyen de paiement : une commande payée à la livraison ne passe jamais par AwaitingPayment / Paid.
/// </summary>
public static class OrderStateMachine
{
    /// <summary>États avant paiement : le client peut encore annuler, le système faire expirer.</summary>
    private static readonly OrderStatus[] BeforePayment = [OrderStatus.Placed, OrderStatus.AcceptedByStore, OrderStatus.AwaitingPayment];

    /// <summary>Retour du stock réservé : la commande ne sera jamais préparée (ou le colis revient au magasin).</summary>
    /// <summary>
    /// Sans livraison en cours, la commande est une mission proposée aux livreurs de la ville : acceptée par le magasin, ou
    /// reproposée après l'abandon d'un livreur (elle garde alors son état : paiement attendu, payée, en préparation, prête).
    /// </summary>
    public static readonly OrderStatus[] Offerable =
        [OrderStatus.AcceptedByStore, OrderStatus.AwaitingPayment, OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.ReadyForPickup];

    public static bool ReleasesStock(OrderStatus status) =>
        status is OrderStatus.RejectedByStore or OrderStatus.Cancelled or OrderStatus.Expired
            or OrderStatus.DeliveryFailed; // échec de livraison : colis rapporté au magasin

    public static bool IsFinal(OrderStatus status) => AllowedTargets(status, PaymentMethod.MtnMobileMoney).Count == 0
        && AllowedTargets(status, PaymentMethod.CashOnDelivery).Count == 0;

    public static bool IsMobileMoney(PaymentMethod method) =>
        method is PaymentMethod.MtnMobileMoney or PaymentMethod.OrangeMoney;

    public static bool CanCancelByClient(OrderStatus status) => BeforePayment.Contains(status);

    /// <summary>Montant que le livreur encaisse en espèces à la remise : le total à la livraison, rien pour Mobile Money.</summary>
    public static decimal CashToCollect(Order order) => IsMobileMoney(order.PaymentMethod) ? 0 : order.Total;

    /// <summary>« Payer maintenant » : seulement quand le magasin ET un livreur ont accepté (jamais avant).</summary>
    public static bool CanPay(OrderStatus status) => status == OrderStatus.AwaitingPayment;

    /// <summary>Mobile Money ↔ paiement à la livraison : tant que la commande n'est ni payée ni en préparation.</summary>
    public static bool CanChangePaymentMethod(OrderStatus status) => BeforePayment.Contains(status);

    /// <summary>
    /// Le client peut encore indiquer ou corriger où le livrer (écran 11b) : jusqu'à ce que le livreur parte avec la commande.
    /// </summary>
    public static bool CanChangeDeliveryLocation(OrderStatus status) =>
        status is OrderStatus.Placed or OrderStatus.AcceptedByStore or OrderStatus.AwaitingPayment
            or OrderStatus.Paid or OrderStatus.Preparing or OrderStatus.ReadyForPickup;

    public static IReadOnlyList<OrderStatus> AllowedTargets(OrderStatus from, PaymentMethod method)
    {
        var mobileMoney = IsMobileMoney(method);
        return from switch
        {
            OrderStatus.Placed => [OrderStatus.AcceptedByStore, OrderStatus.RejectedByStore, OrderStatus.Cancelled, OrderStatus.Expired],
            OrderStatus.AcceptedByStore => mobileMoney
                ? [OrderStatus.AwaitingPayment, OrderStatus.Cancelled, OrderStatus.Expired]
                : [OrderStatus.Preparing, OrderStatus.Cancelled, OrderStatus.Expired],
            OrderStatus.AwaitingPayment when mobileMoney => [OrderStatus.Paid, OrderStatus.PaymentReview, OrderStatus.Cancelled, OrderStatus.Expired],
            OrderStatus.PaymentReview when mobileMoney => [OrderStatus.Paid, OrderStatus.Cancelled], // décision d'un administrateur
            OrderStatus.Paid when mobileMoney => [OrderStatus.Preparing],
            OrderStatus.Preparing => [OrderStatus.ReadyForPickup, OrderStatus.InDelivery],
            OrderStatus.ReadyForPickup => [OrderStatus.InDelivery],
            OrderStatus.InDelivery => [OrderStatus.Delivered, OrderStatus.DeliveryFailed],
            _ => [],
        };
    }

    public static bool CanTransition(OrderStatus from, OrderStatus to, PaymentMethod method) =>
        AllowedTargets(from, method).Contains(to);

    /// <summary>Lève une erreur 409 si la transition est interdite.</summary>
    public static void EnsureCanTransition(OrderStatus from, OrderStatus to, PaymentMethod method)
    {
        if (!CanTransition(from, to, method))
        {
            throw ApiException.Conflict(
                $"Action impossible : la commande est « {Label(from)} » et ne peut pas passer à « {Label(to)} ».",
                "invalid_transition");
        }
    }

    /// <summary>Libellé dans une phrase (« en attente du magasin ») : <see cref="OrderStatusLabels"/>, partagé.</summary>
    public static string Label(OrderStatus status) => OrderStatusLabels.InSentence(status);
}
