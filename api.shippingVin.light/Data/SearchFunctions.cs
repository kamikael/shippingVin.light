using System.Globalization;
using System.Text;

namespace api.shippingVin.light.Data;

/// <summary>Fonctions SQL de recherche, utilisables dans les requêtes LINQ.</summary>
public static class SearchFunctions
{
    /// <summary>
    /// Fonction SQL créée par la migration AddCatalogueClient : enveloppe IMMUTABLE de unaccent()
    /// (obligatoire pour pouvoir l'indexer).
    /// </summary>
    public const string UnaccentFunctionName = "f_unaccent";

    /// <summary>Traduite en f_unaccent(texte) par EF ; ne s'exécute jamais en C#.</summary>
    public static string Unaccent(string text) =>
        throw new NotSupportedException("SearchFunctions.Unaccent ne s'utilise que dans une requête EF.");

    /// <summary>Retire les accents côté C# (« Rosé » → « Rose ») pour le terme saisi.</summary>
    public static string RemoveAccents(string text)
    {
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(c);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
