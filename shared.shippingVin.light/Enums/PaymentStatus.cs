using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>État du paiement d'une commande.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaymentStatus>))]
public enum PaymentStatus
{
    /// <summary>Pas encore demandé (« à venir ») : on attend l'accord magasin + livreur, ou la livraison pour les espèces.</summary>
    Pending = 1,

    /// <summary>Demande envoyée à l'opérateur, en attente de validation par le client sur son téléphone.</summary>
    AwaitingConfirmation = 2,

    /// <summary>Confirmé par l'opérateur, ou espèces encaissées par le livreur.</summary>
    Paid = 3,

    /// <summary>Refusé par l'opérateur (solde insuffisant, code erroné…).</summary>
    Failed = 4,

    /// <summary>La demande a expiré sans validation du client.</summary>
    Expired = 5,

    /// <summary>Payé puis commande refusée ou annulée : remboursement à faire (« à rembourser »).</summary>
    RefundPending = 6,

    /// <summary>Remboursement effectué et noté par un administrateur.</summary>
    Refunded = 7,

    /// <summary>Commande annulée avant tout paiement.</summary>
    Cancelled = 8
}
