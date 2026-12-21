using api.shippingVin.light.Addresses;
using api.shippingVin.light.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Addresses;

namespace api.shippingVin.light.Controllers;

/// <summary>Adresses enregistrées du client connecté (« Mes adresses », « Nouvelle adresse »).</summary>
[ApiController]
[Authorize(Roles = AppRoles.Client)]
[Produces("application/json")]
[Tags("Adresses")]
public sealed class AddressesController(AddressService addresses) : ControllerBase
{
    /// <summary>Mes adresses : celle par défaut d'abord, puis les plus récentes.</summary>
    [HttpGet(ApiRoutes.Addresses.Base)]
    public Task<IReadOnlyList<AddressResponse>> GetMine(CancellationToken cancellationToken) =>
        addresses.ListAsync(User.GetUserId(), cancellationToken);

    /// <summary>Ajoute une adresse (la première devient celle par défaut). Position hors de la zone de la ville : 400.</summary>
    [HttpPost(ApiRoutes.Addresses.Base)]
    [ProducesResponseType<AddressResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AddressResponse>> Create(SaveAddressRequest request, CancellationToken cancellationToken)
    {
        var created = await addresses.CreateAsync(User.GetUserId(), request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut(ApiRoutes.Addresses.ById)]
    [ProducesResponseType<AddressResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<AddressResponse> Update(Guid id, SaveAddressRequest request, CancellationToken cancellationToken) =>
        addresses.UpdateAsync(User.GetUserId(), id, request, cancellationToken);

    /// <summary>Supprime l'adresse (les commandes passées gardent leur copie). Si c'était celle par défaut, la plus récente le devient.</summary>
    [HttpDelete(ApiRoutes.Addresses.ById)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await addresses.DeleteAsync(User.GetUserId(), id, cancellationToken);
        return NoContent();
    }
}
