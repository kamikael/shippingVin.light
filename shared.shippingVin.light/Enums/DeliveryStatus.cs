using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>État de la mission de livraison associée à une commande.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DeliveryStatus>))]
public enum DeliveryStatus
{
    /// <summary>Le magasin a accepté : recherche d'un livreur.</summary>
    SearchingDriver = 1,

    /// <summary>Un livreur a accepté la mission.</summary>
    DriverAssigned = 2,

    /// <summary>Commande récupérée au magasin (« confiée au livreur »).</summary>
    PickedUp = 3,

    /// <summary>En route vers le client.</summary>
    InTransit = 4,

    /// <summary>Remise au client après vérification de la pièce d'identité.</summary>
    Delivered = 5,

    /// <summary>Remise refusée (âge non prouvé) ou impossible (client absent) : crée un signalement.</summary>
    Failed = 6,

    /// <summary>Mission annulée (commande annulée ou expirée).</summary>
    Cancelled = 7
}
