using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>« Pièce présentée » au contrôle d'âge (écran Remise).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<IdDocumentType>))]
public enum IdDocumentType
{
    NationalIdCard = 1,
    Passport = 2,
    DrivingLicence = 3,
}
