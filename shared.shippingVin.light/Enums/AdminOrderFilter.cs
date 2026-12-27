using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Puces de la page A4 « Commandes et paiements ».</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AdminOrderFilter>))]
public enum AdminOrderFilter
{
    /// <summary>Pas encore livrées ni arrêtées (à accepter, recherche livreur, paiement, préparation, livraison).</summary>
    InProgress = 1,

    Delivered = 2,

    /// <summary>Refusées, annulées, expirées, livraison échouée.</summary>
    Stopped = 3,

    /// <summary>Paiement Mobile Money reçu à rendre au client.</summary>
    ToRefund = 4,
}
