using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Groupe d'une catégorie : filtres « Vins / Bières / Champagnes » des écrans 05 et 06.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CategoryGroup>))]
public enum CategoryGroup
{
    Wine = 1,
    Beer = 2,
    Champagne = 3,

    /// <summary>Hors filtres (ex. coffrets) : visible seulement dans « Tout ».</summary>
    Other = 4
}
