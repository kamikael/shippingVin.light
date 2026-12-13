using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Moyen de paiement (activables dans le back office).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PaymentMethod>))]
public enum PaymentMethod
{
    MtnMobileMoney = 1,
    OrangeMoney = 2,

    /// <summary>Espèces remises au livreur.</summary>
    CashOnDelivery = 3
}
