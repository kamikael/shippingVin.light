using api.shippingVin.light.Auth;
using api.shippingVin.light.Offers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Controllers;

/// <summary>
/// Back office : demandes d'offre de la semaine des magasins. Pending → Approved (visible chez les clients)
/// ou Rejected (motif obligatoire, visible par le magasin qui peut corriger et renvoyer).
/// </summary>
[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
[Tags("Admin · Offres")]
public sealed class AdminOffersController(StoreOfferService offers) : ControllerBase
{
    [HttpGet(ApiRoutes.Admin.Offers)]
    public Task<AdminOffersResponse> GetOffers(
        [FromQuery] OfferStatus? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        offers.ListForAdminAsync(status, page, pageSize, cancellationToken);

    /// <summary>Valide : visible tout de suite sur l'accueil des clients de la ville. Déjà traitée ou terminée : 409.</summary>
    [HttpPost(ApiRoutes.Admin.ApproveOffer)]
    [ProducesResponseType<AdminOfferListItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<AdminOfferListItem> Approve(Guid id, CancellationToken cancellationToken) =>
        offers.ApproveAsync(id, User.GetUserId(), cancellationToken);

    [HttpPost(ApiRoutes.Admin.RejectOffer)]
    [ProducesResponseType<AdminOfferListItem>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<AdminOfferListItem> Reject(Guid id, RejectOfferRequest request, CancellationToken cancellationToken) =>
        offers.RejectAsync(id, User.GetUserId(), request.Reason, cancellationToken);
}
