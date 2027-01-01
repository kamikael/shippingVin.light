using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Devices;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit des appareils de l'utilisateur connecté (notifications push).</summary>
public interface IDevicesApi
{
    /// <summary>Enregistre (ou met à jour) le jeton FCM de ce téléphone : à chaque connexion et à chaque nouveau jeton.</summary>
    [Post("/" + ApiRoutes.Devices.Base)]
    Task RegisterAsync([Body] RegisterDeviceRequest request, CancellationToken cancellationToken = default);

    /// <summary>Déconnexion : ce téléphone ne reçoit plus les notifications du compte.</summary>
    [Delete("/" + ApiRoutes.Devices.ByToken)]
    Task UnregisterAsync(string token, CancellationToken cancellationToken = default);
}
