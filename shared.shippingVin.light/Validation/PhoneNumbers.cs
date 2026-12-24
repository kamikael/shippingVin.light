using System.Text.RegularExpressions;

namespace shared.shippingVin.light.Validation;

/// <summary>
/// Normalise les numéros au format E.164 (+237677458912), pour qu'un même numéro saisi
/// « 6 77 45 89 12 » ou « +237 677 45 89 12 » corresponde au même compte.
/// </summary>
public static partial class PhoneNumbers
{
    /// <summary>Indicatif par défaut (Cameroun au lancement) : numéros saisis sans indicatif.</summary>
    public const string CameroonCountryCode = "237";

    public static bool TryNormalize(string? input, string defaultCountryCode, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var compact = Separators().Replace(input.Trim(), string.Empty);

        if (compact.StartsWith("00", StringComparison.Ordinal))
        {
            compact = "+" + compact[2..];
        }
        else if (!compact.StartsWith('+'))
        {
            compact = "+" + defaultCountryCode + compact;
        }

        if (!E164().IsMatch(compact))
        {
            return false;
        }

        // Cameroun : +237 suivi de 9 chiffres exactement (mobiles 6…, fixes 2…).
        if (compact.StartsWith("+237", StringComparison.Ordinal) && compact.Length != 4 + 9)
        {
            return false;
        }

        normalized = compact;
        return true;
    }

    [GeneratedRegex(@"[\s.\-()]")]
    private static partial Regex Separators();

    [GeneratedRegex(@"^\+[1-9]\d{7,14}$")]
    private static partial Regex E164();
}
