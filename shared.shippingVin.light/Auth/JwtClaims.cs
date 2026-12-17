using System.Security.Claims;
using System.Text;
using System.Text.Json;

using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Auth;

/// <summary>
/// Lit les claims du JWT émis par l'API (sub, name, role…), sans vérifier la signature : la vérification est faite
/// par l'API à chaque appel. Ici, les claims servent seulement à l'affichage et au routage (pages du back office,
/// choix du Shell dans l'app mobile).
/// </summary>
public static class JwtClaims
{
    public const string Role = "role";
    public const string Name = "name";
    public const string Subject = "sub";

    public static ClaimsPrincipal ToPrincipal(string jwt)
    {
        var parts = jwt.Split('.');
        if (parts.Length != 3)
        {
            return new ClaimsPrincipal(new ClaimsIdentity());
        }

        var claims = new List<Claim>();
        using var payload = JsonDocument.Parse(Base64UrlDecode(parts[1]));
        foreach (var property in payload.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Array)
            {
                claims.AddRange(property.Value.EnumerateArray().Select(v => new Claim(property.Name, ValueOf(v))));
            }
            else
            {
                claims.Add(new Claim(property.Name, ValueOf(property.Value)));
            }
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "jwt", nameType: Name, roleType: Role));
    }

    /// <summary>Rôles portés par le jeton (claim « role », valeur simple ou tableau). Liste vide si le jeton est illisible.</summary>
    public static IReadOnlyList<UserRole> Roles(string? jwt)
    {
        if (string.IsNullOrWhiteSpace(jwt))
        {
            return [];
        }

        try
        {
            return ToPrincipal(jwt).FindAll(Role)
                .Select(c => Enum.TryParse<UserRole>(c.Value, ignoreCase: false, out var role) && Enum.IsDefined(role) ? role : (UserRole?)null)
                .OfType<UserRole>()
                .Distinct()
                .ToList();
        }
        catch (Exception e) when (e is FormatException or JsonException or ArgumentException)
        {
            return [];
        }
    }

    private static string ValueOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

    private static byte[] Base64UrlDecode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
        return Convert.FromBase64String(base64);
    }
}
