using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Orders;

/// <summary>Libellés français des statuts de commande, les mêmes dans l'app, le back-office et les messages de l'API.</summary>
public static class OrderStatusLabels
{
    public static string Of(OrderStatus status) => status switch
    {
        OrderStatus.Placed => "En attente du magasin",
        OrderStatus.AcceptedByStore => "En recherche de livreur",
        OrderStatus.AwaitingPayment => "En attente de paiement",
        OrderStatus.Paid => "Payée",
        OrderStatus.PaymentReview => "Paiement en vérification",
        OrderStatus.Preparing => "En préparation",
        OrderStatus.ReadyForPickup => "Prête",
        OrderStatus.InDelivery => "En livraison",
        OrderStatus.Delivered => "Livrée",
        OrderStatus.RejectedByStore => "Refusée par le magasin",
        OrderStatus.Cancelled => "Annulée",
        OrderStatus.Expired => "Expirée",
        OrderStatus.DeliveryFailed => "Livraison échouée",
        _ => status.ToString(),
    };

    /// <summary>Dans une phrase : « la commande est en attente du magasin ».</summary>
    public static string InSentence(OrderStatus status)
    {
        var label = Of(status);
        return char.ToLowerInvariant(label[0]) + label[1..];
    }
}
