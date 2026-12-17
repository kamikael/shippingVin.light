using System.Globalization;

namespace mobile.shippingVin.light.ViewModels.Store;

/// <summary>Formats d'affichage et de saisie (FCFA sans décimales, séparateur de milliers « 6 800 »).</summary>
public static class Formats
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    public static string Fcfa(decimal amount) => $"{Thousands(amount)} F";

    /// <summary>« 6 800 » avec une espace ordinaire (les espaces fines de fr-FR passent mal dans les champs).</summary>
    public static string Thousands(decimal amount) =>
        amount.ToString("#,0", French).Replace('\u202F', ' ').Replace('\u00A0', ' ');

    /// <summary>Lit un montant ou un nombre saisi : espaces ignorées, virgule ou point décimal.</summary>
    public static bool TryParseDecimal(string? text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var cleaned = new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray()).Replace(',', '.');
        return decimal.TryParse(cleaned, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    public static bool TryParseInt(string? text, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var cleaned = new string(text.Where(c => !char.IsWhiteSpace(c)).ToArray());
        return int.TryParse(cleaned, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    public static string Degree(decimal degree) => degree.ToString("0.#", French);
}
