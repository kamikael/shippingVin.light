using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Auth;

/// <summary>Noms des rôles pour [Authorize(Roles = ...)] : mêmes valeurs que l'enum partagé UserRole.</summary>
public static class AppRoles
{
    public const string Admin = nameof(UserRole.Admin);
    public const string Store = nameof(UserRole.Store);
    public const string Driver = nameof(UserRole.Driver);
    public const string Client = nameof(UserRole.Client);
}
