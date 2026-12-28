using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>
/// Étape d'une livraison (classe d'association commande – livreur). « Proposée » n'est pas une étape : c'est une
/// commande acceptée par le magasin qui n'a pas encore de livraison en cours.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<DeliveryStatus>))]
public enum DeliveryStatus
{
    /// <summary>Le livreur a accepté la mission.</summary>
    Accepted = 1,

    /// <summary>Arrivé au magasin.</summary>
    AtStore = 2,

    /// <summary>« J'ai récupéré la commande » : en route vers le client.</summary>
    PickedUp = 3,

    /// <summary>Arrivé chez le client.</summary>
    AtCustomer = 4,

    /// <summary>Remise au client après vérification de l'âge.</summary>
    Delivered = 5,

    /// <summary>Remise impossible (âge non prouvé, client absent…), avec motif.</summary>
    Failed = 6,

    /// <summary>Le livreur a abandonné, ou la commande a été annulée / a expiré pendant sa mission.</summary>
    Abandoned = 7,
}
