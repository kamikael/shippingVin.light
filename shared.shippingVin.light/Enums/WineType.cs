using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>
/// Type de vin (caractéristique fixe d'un produit vin).
/// Les catégories du catalogue (Vins, Bières, Coffrets…) sont gérées par l'admin et vivent en base.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<WineType>))]
public enum WineType
{
    Red = 1,
    White = 2,
    Rose = 3,
    Sparkling = 4,
    Champagne = 5,

    /// <summary>Vins doux / liquoreux.</summary>
    Sweet = 6
}
