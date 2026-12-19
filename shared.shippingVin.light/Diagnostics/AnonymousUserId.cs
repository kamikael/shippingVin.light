using System.Security.Cryptography;
using System.Text;

namespace shared.shippingVin.light.Diagnostics;

/// <summary>
/// Identifiant envoyé aux outils de diagnostic (Crashlytics) à la place de l'id du compte :
/// stable pour un même utilisateur (on regroupe ses plantages), mais impossible à relier au compte
/// sans connaître l'id d'origine. Aucune donnée personnelle (nom, téléphone, e-mail) n'est envoyée.
/// </summary>
public static class AnonymousUserId
{
    private const string Salt = "boitexpress-diagnostics:";

    /// <summary>16 caractères hexadécimaux (64 bits du SHA-256 de l'id salé).</summary>
    public static string For(Guid userId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Salt + userId.ToString("N")));
        return Convert.ToHexStringLower(hash.AsSpan(0, 8));
    }
}
