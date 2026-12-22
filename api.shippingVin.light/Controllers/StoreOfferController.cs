using api.shippingVin.light.Auth;
using api.shippingVin.light.Offers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Offers;

namespace api.shippingVin.light.Controllers;

/// <summary>Offre de la semaine du magasin connecté, affichée sur l'accueil des clients de sa ville.</summary>
[ApiController]
[Authorize(Roles = AppRoles.Store)]
[Produces("application/json")]
[Tags("Espace magasin · Offre de la semaine")]
public sealed class StoreOfferController(StoreOfferService offers) : ControllerBase
{
    /// <summary>Offre en cours ou terminée (HasOffer = false : aucune), avec les dates possibles pour la fin.</summary>
    [HttpGet(ApiRoutes.StoreSpace.Offer)]
    public Task<MyStoreOfferResponse> GetMine(CancellationToken cancellationToken) =>
        offers.GetMineAsync(User.GetUserId(), cancellationToken);

    /// <summary>Crée l'offre ou remplace l'actuelle. Fin passée ou au-delà de 14 jours : 400.</summary>
    [HttpPut(ApiRoutes.StoreSpace.Offer)]
    [ProducesResponseType<MyStoreOfferResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<MyStoreOfferResponse> Save(SaveStoreOfferRequest request, CancellationToken cancellationToken) =>
        offers.SaveMineAsync(User.GetUserId(), request, cancellationToken);

    /// <summary>Retire l'offre de l'accueil (sans effet s'il n'y en a pas).</summary>
    [HttpDelete(ApiRoutes.StoreSpace.Offer)]
    public Task<MyStoreOfferResponse> Delete(CancellationToken cancellationToken) =>
        offers.DeleteMineAsync(User.GetUserId(), cancellationToken);
}
