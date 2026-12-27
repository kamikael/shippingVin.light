using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>
/// Étape d'une commande (une commande = un magasin). Transitions autorisées : OrderStateMachine (API).
/// Mobile Money : Placed → AcceptedByStore → AwaitingPayment → Paid → Preparing → InDelivery → Delivered.
/// Paiement à la livraison : Placed → AcceptedByStore → Preparing → InDelivery → Delivered.
/// Le paiement Mobile Money n'est demandé qu'après l'accord du magasin ET d'un livreur.
/// Sorties : RejectedByStore (depuis Placed), Cancelled et Expired (avant paiement), DeliveryFailed (en livraison).
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<OrderStatus>))]
public enum OrderStatus
{
    /// <summary>Envoyée, en attente d'acceptation par le magasin.</summary>
    Placed = 1,

    /// <summary>Acceptée par le magasin, recherche d'un livreur en cours.</summary>
    AcceptedByStore = 2,

    /// <summary>Magasin et livreur d'accord, en attente du paiement Mobile Money.</summary>
    AwaitingPayment = 3,

    /// <summary>Magasin et livreur d'accord (et payée pour Mobile Money) : le magasin prépare.</summary>
    Preparing = 4,

    /// <summary>Confiée au livreur, en cours de livraison.</summary>
    InDelivery = 5,

    /// <summary>Remise au client après vérification de l'âge.</summary>
    Delivered = 6,

    /// <summary>Paiement Mobile Money confirmé par l'opérateur ; le magasin va préparer.</summary>
    Paid = 7,

    /// <summary>
    /// Bloquée : le montant reçu de l'opérateur ne correspond pas au total. Un administrateur vérifie
    /// (ni expiration, ni annulation par le client).
    /// </summary>
    PaymentReview = 8,

    /// <summary>Préparée par le magasin (« Marquer comme prête ») : le livreur peut venir la chercher.</summary>
    ReadyForPickup = 9,

    // --- États finaux d'échec ---

    /// <summary>Refusée par le magasin (avec motif).</summary>
    RejectedByStore = 10,

    /// <summary>Annulée par le client ou un administrateur.</summary>
    Cancelled = 11,

    /// <summary>Délai dépassé (acceptation magasin, livreur ou paiement).</summary>
    Expired = 12,

    /// <summary>Remise impossible : âge non prouvé, client absent…</summary>
    DeliveryFailed = 13
}
