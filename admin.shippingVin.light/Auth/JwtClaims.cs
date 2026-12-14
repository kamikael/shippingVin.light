using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace admin.shippingVin.light.Auth;

/// <summary>
/// Lit les claims du JWT émis par l'API (sub, name, role…), sans vérifier la signature : la vérification est faite
/// par l'API à chaque appel. Ici, les claims servent seulement à l'affichage et au routage des pages.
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

    private static string ValueOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();

    private static byte[] Base64UrlDecode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 = base64.PadRight(base64.Length + (4 - base64.Length % 4) % 4, '=');
        return Convert.FromBase64String(base64);
    }
}
