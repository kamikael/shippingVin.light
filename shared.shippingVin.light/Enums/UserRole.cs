using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Rôle d'un compte sur la plateforme.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UserRole>))]
public enum UserRole
{
    Client = 1,
    Store = 2,
    Driver = 3,
    Admin = 4
}
