using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Statut d'une ville. Seules les villes <see cref="Active"/> sont proposées aux clients et aux magasins.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CityStatus>))]
public enum CityStatus
{
    Active = 1,

    /// <summary>Annoncée (« bientôt ») dans le back office, pas encore proposée dans l'app.</summary>
    ComingSoon = 2,

    /// <summary>Retirée (à la place d'une suppression quand elle est utilisée).</summary>
    Inactive = 3
}
