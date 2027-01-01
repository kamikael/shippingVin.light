using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Système du téléphone qui reçoit les notifications push (table Device).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DevicePlatform>))]
public enum DevicePlatform
{
    Android = 1,
    iOS = 2,
}
