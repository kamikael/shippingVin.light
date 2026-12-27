using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Orders;

/// <summary>
/// Temps réel (<c>HubEvents.OrderStatusChanged</c>, écran 08b) : nouvel état d'une commande, envoyé au client et au
/// magasin. Après un refus ou une expiration, <paramref name="SuggestOrderElsewhere"/> : proposer « Commander ailleurs ».
/// </summary>
/// <param name="Reason">Pourquoi (refus du magasin, délai dépassé…), à afficher au client ; null sinon.</param>
public sealed record OrderStatusChangedEvent(
    string Reference,
    OrderStatus Status,
    PaymentMethod PaymentMethod,
    string? Reason,
    bool CanPay,
    bool SuggestOrderElsewhere,
    DateTime ChangedAt);

/// <summary>Temps réel (<c>HubEvents.NewOrder</c>) : nouvelle commande à accepter ou refuser (magasin).</summary>
public sealed record NewOrderEvent(string Reference, decimal Total, int ItemCount, PaymentMethod PaymentMethod, DateTime CreatedAt);

/// <summary>
/// Temps réel (<c>HubEvents.MissionOffered</c>) : commande acceptée par un magasin, proposée aux livreurs de sa ville.
/// </summary>
/// <param name="CashToCollect">« À encaisser 25 500 F » : total à encaisser en espèces auprès du client (paiement à la
/// livraison) ; 0 pour Mobile Money (payé avant le départ du livreur).</param>
public sealed record MissionOfferedEvent(string Reference, Guid StoreId, string StoreName, string StoreAddress, decimal DeliveryFee, decimal CashToCollect = 0);

/// <summary>Temps réel (<c>HubEvents.MissionWithdrawn</c>) : mission prise, expirée ou annulée, à retirer de la liste.</summary>
public sealed record MissionWithdrawnEvent(string Reference);
