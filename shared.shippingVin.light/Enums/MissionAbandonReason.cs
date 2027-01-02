using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>« Je ne peux plus faire cette mission » (avant la récupération) : motif choisi par le livreur.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MissionAbandonReason>))]
public enum MissionAbandonReason
{
    /// <summary>Panne du véhicule.</summary>
    VehicleBreakdown = 1,

    /// <summary>Accident ou blessure.</summary>
    Accident = 2,

    /// <summary>Autre empêchement.</summary>
    Other = 3,
}
