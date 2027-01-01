using api.shippingVin.light.Auth;
using api.shippingVin.light.Devices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Devices;

namespace api.shippingVin.light.Controllers;

/// <summary>Appareils de l'utilisateur connecté : jetons FCM des notifications push (client, magasin, livreur).</summary>
[ApiController]
[Authorize]
[Produces("application/json")]
[Tags("Appareils (notifications push)")]
public sealed class DevicesController(DeviceService devices) : ControllerBase
{
    /// <summary>Enregistre ou met à jour le jeton FCM de ce téléphone (à chaque connexion et à chaque nouveau jeton).</summary>
    [HttpPost(ApiRoutes.Devices.Base)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register(RegisterDeviceRequest request, CancellationToken cancellationToken)
    {
        await devices.RegisterAsync(User.GetUserId(), request, cancellationToken);
        return NoContent();
    }

    /// <summary>Déconnexion : retire ce téléphone des appareils du compte.</summary>
    [HttpDelete(ApiRoutes.Devices.ByToken)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unregister(string token, CancellationToken cancellationToken)
    {
        await devices.UnregisterAsync(User.GetUserId(), token, cancellationToken);
        return NoContent();
    }
}
