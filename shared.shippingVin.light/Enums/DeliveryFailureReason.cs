using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>« Impossible de livrer ? » (écran Remise) : motif d'échec choisi par le livreur.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DeliveryFailureReason>))]
public enum DeliveryFailureReason
{
    /// <summary>Pièce refusée : le client ne prouve pas qu'il est majeur (signalement créé).</summary>
    AgeNotProven = 1,

    /// <summary>La pièce montre que le client est mineur (signalement créé).</summary>
    CustomerMinor = 2,

    /// <summary>Personne à l'adresse.</summary>
    CustomerAbsent = 3,

    /// <summary>Le client ne répond pas au téléphone.</summary>
    CustomerUnreachable = 4,

    /// <summary>Adresse introuvable.</summary>
    AddressNotFound = 5,
}
