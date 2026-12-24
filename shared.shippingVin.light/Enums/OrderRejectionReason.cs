using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Motif du refus d'une commande par le magasin (écran MagCommande).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<OrderRejectionReason>))]
public enum OrderRejectionReason
{
    /// <summary>Un produit n'est plus en stock.</summary>
    OutOfStock = 1,

    /// <summary>Le magasin ne peut pas servir la commande maintenant (fermé).</summary>
    StoreClosed = 2,

    /// <summary>Autre motif, précisé par le magasin.</summary>
    Other = 3
}
