using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Auth;

/// <summary>Espace de l'app mobile ouvert après la connexion (un Shell par espace).</summary>
public enum AppSpace
{
    /// <summary>Rôle sans espace mobile (administrateur) : il utilise le back office.</summary>
    None = 0,
    Client = 1,
    Driver = 2,
    Store = 3
}

public static class AppSpaces
{
    /// <summary>
    /// Espace à ouvrir selon les rôles du JWT. Un compte n'a en pratique qu'un rôle ; s'il en a plusieurs,
    /// l'espace professionnel l'emporte (livreur, puis magasin), puis client.
    /// </summary>
    public static AppSpace For(IReadOnlyCollection<UserRole> roles) =>
        roles.Contains(UserRole.Driver) ? AppSpace.Driver
        : roles.Contains(UserRole.Store) ? AppSpace.Store
        : roles.Contains(UserRole.Client) ? AppSpace.Client
        : AppSpace.None;
}
