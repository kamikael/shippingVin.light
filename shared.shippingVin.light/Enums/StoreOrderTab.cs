using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Onglets de « Commandes du magasin ».</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StoreOrderTab>))]
public enum StoreOrderTab
{
    /// <summary>À accepter ou refuser.</summary>
    New = 1,

    /// <summary>Acceptées, pas encore livrées (recherche de livreur, attente du paiement, à préparer, prête, en livraison).</summary>
    InProgress = 2,

    /// <summary>Livrées, refusées, annulées, expirées.</summary>
    Done = 3,
}
