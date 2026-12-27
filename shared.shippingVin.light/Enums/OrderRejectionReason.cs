using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Motif du refus d'une commande par le magasin (écran MagCommande).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<OrderRejectionReason>))]
public enum OrderRejectionReason
{
    /// <summary>Un produit n'est plus en stock.</summary>
    OutOfStock = 1,

    /// <summary>« Magasin sur le point de fermer » : il ne peut pas servir la commande maintenant.</summary>
    StoreClosed = 2,

    /// <summary>Autre motif, précisé par le magasin.</summary>
    Other = 3,

    /// <summary>Le produit existe mais pas dans la quantité demandée.</summary>
    QuantityUnavailable = 4
}
