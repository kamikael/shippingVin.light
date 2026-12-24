using shared.shippingVin.light.Validation;

namespace api.shippingVin.light.Auth;

/// <summary>
/// Section « Phone » : indicatif appliqué aux numéros saisis sans indicatif (Cameroun au lancement).
/// Normalisation : <see cref="PhoneNumbers"/> (projet partagé, mêmes règles dans l'app).
/// </summary>
public class PhoneOptions
{
    public const string SectionName = "Phone";

    public string DefaultCountryCode { get; set; } = PhoneNumbers.CameroonCountryCode;
}
