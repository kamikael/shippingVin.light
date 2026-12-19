using System.Text.RegularExpressions;
using Serilog.Core;
using Serilog.Events;

namespace api.shippingVin.light.Observability;

/// <summary>
/// Dernier enrichisseur Serilog : masque les données sensibles avant qu'elles n'atteignent la console ou le fichier.
/// - propriété au nom sensible (mot de passe, jeton, secret, numéro de carte…) → « *** » ;
/// - propriété de numéro de téléphone (identifiant de connexion, numéro Mobile Money) → 3 derniers chiffres seulement ;
/// - dans tout texte : JWT, « Bearer … » et numéros de carte bancaire sont remplacés.
/// Les objets, listes et dictionnaires sont parcourus. Le message affiché étant rendu à partir des propriétés,
/// il est masqué lui aussi.
/// </summary>
public sealed partial class SensitiveDataMasker : ILogEventEnricher
{
    public const string Mask = "***";

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        // Copie : on modifie la collection pendant le parcours.
        foreach (var (name, value) in logEvent.Properties.ToList())
        {
            var masked = MaskProperty(name, value);
            if (!ReferenceEquals(masked, value))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, masked));
            }
        }
    }

    /// <summary>Renvoie la même instance si rien n'est à masquer (évite des allocations sur chaque log).</summary>
    public static LogEventPropertyValue MaskProperty(string name, LogEventPropertyValue value)
    {
        if (IsSecretName(name))
        {
            return new ScalarValue(Mask);
        }

        if (IsPhoneName(name))
        {
            return value is ScalarValue { Value: not null } phone ? new ScalarValue(MaskPhone(phone.Value.ToString()!)) : value;
        }

        return MaskValue(value);
    }

    private static LogEventPropertyValue MaskValue(LogEventPropertyValue value)
    {
        switch (value)
        {
            case ScalarValue { Value: string text }:
                var cleaned = MaskText(text);
                return ReferenceEquals(cleaned, text) ? value : new ScalarValue(cleaned);

            case StructureValue structure:
            {
                var changed = false;
                var properties = structure.Properties.Select(p =>
                {
                    var masked = MaskProperty(p.Name, p.Value);
                    changed |= !ReferenceEquals(masked, p.Value);
                    return new LogEventProperty(p.Name, masked);
                }).ToList();
                return changed ? new StructureValue(properties, structure.TypeTag) : value;
            }

            case SequenceValue sequence:
            {
                var changed = false;
                var elements = sequence.Elements.Select(e =>
                {
                    var masked = MaskValue(e);
                    changed |= !ReferenceEquals(masked, e);
                    return masked;
                }).ToList();
                return changed ? new SequenceValue(elements) : value;
            }

            case DictionaryValue dictionary:
            {
                var changed = false;
                var entries = dictionary.Elements.Select(e =>
                {
                    var masked = e.Key.Value is string key ? MaskProperty(key, e.Value) : MaskValue(e.Value);
                    changed |= !ReferenceEquals(masked, e.Value);
                    return new KeyValuePair<ScalarValue, LogEventPropertyValue>(e.Key, masked);
                }).ToList();
                return changed ? new DictionaryValue(entries) : value;
            }

            default:
                return value;
        }
    }

    /// <summary>Masque JWT, en-tête Bearer et numéros de carte dans un texte libre. Même instance si rien trouvé.</summary>
    public static string MaskText(string text)
    {
        if (text.Length < 12)
        {
            return text;
        }

        var result = Jwt().Replace(text, Mask);
        result = Bearer().Replace(result, "Bearer " + Mask);
        result = CardNumber().Replace(result, m => IsLuhnValid(m.Value) ? Mask + LastDigits(m.Value, 4) : m.Value);
        return result == text ? text : result;
    }

    public static string MaskPhone(string phone)
    {
        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        return digits.Length <= 3 ? Mask : Mask + digits[^3..];
    }

    public static bool IsSecretName(string name) => SecretName().IsMatch(name);

    private static bool IsPhoneName(string name) => PhoneName().IsMatch(name);

    private static string LastDigits(string value, int count)
    {
        var digits = new string(value.Where(char.IsAsciiDigit).ToArray());
        return digits[^count..];
    }

    /// <summary>Contrôle de Luhn : évite de masquer un identifiant numérique qui n'est pas une carte.</summary>
    private static bool IsLuhnValid(string value)
    {
        var digits = value.Where(char.IsAsciiDigit).Select(c => c - '0').ToArray();
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var d = digits[digits.Length - 1 - i];
            if (i % 2 == 1)
            {
                d *= 2;
                if (d > 9) d -= 9;
            }
            sum += d;
        }
        return sum % 10 == 0;
    }

    // Noms de propriétés (anglais et français) : password, NewPassword, refreshToken, AccessToken, Authorization,
    // ClientSecret, ApiKey, CardNumber, Cvv, Pin, MotDePasse, Jeton, NumeroCarte…
    [GeneratedRegex(@"pass(word)?|pwd|motdepasse|mot_de_passe|token|jeton|secret|authorization|api_?key|signature|card|carte|cvv|cvc|\bpan\b|^pin$|iban", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretName();

    // Téléphones, dont le numéro Mobile Money d'un paiement : Phone, PhoneNumber, Telephone, Msisdn, PayerNumber, NumeroPaiement…
    [GeneratedRegex(@"phone|telephone|téléphone|msisdn|payer|numeropaiement|paymentnumber|mobilemoney", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PhoneName();

    [GeneratedRegex(@"\beyJ[\w-]{5,}\.[\w-]{5,}\.[\w-]+", RegexOptions.CultureInvariant)]
    private static partial Regex Jwt();

    [GeneratedRegex(@"\bBearer\s+[^\s""',;]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Bearer();

    // 13 à 19 chiffres, éventuellement séparés par des espaces. Pas de tiret : un GUID tout en chiffres
    // (01234567-8901-…) ne doit pas être pris pour une carte.
    [GeneratedRegex(@"(?<![\w-])\d(?: ?\d){12,18}(?![\w-])", RegexOptions.CultureInvariant)]
    private static partial Regex CardNumber();
}
