using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Type d'un signalement sur un client (page A5 « Clients »).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CustomerReportType>))]
public enum CustomerReportType
{
    /// <summary>Livraison refusée par le livreur : âge non prouvé ou client mineur.</summary>
    AgeRefusedAtDelivery = 1,

    CustomerAbsent = 2,

    RepeatedCancellations = 3,

    Other = 4,
}
