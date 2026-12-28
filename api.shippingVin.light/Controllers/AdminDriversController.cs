using api.shippingVin.light.Auth;
using api.shippingVin.light.Drivers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Controllers;

/// <summary>
/// Back office, page A3 « Livreurs ». En attente → Actif (valider : photo et documents exigés) ou Refusé (motif) ;
/// Actif → Suspendu → Actif. Les documents (fichiers privés) ne sont visibles que par l'admin.
/// </summary>
[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
[Tags("Admin · Livreurs")]
public sealed class AdminDriversController(DriverService drivers) : ControllerBase
{
    /// <summary>Tableau A3 : puces Tous, À valider, Disponibles, En livraison, Suspendus ; ville ; nom ou téléphone.</summary>
    [HttpGet(ApiRoutes.Admin.Drivers)]
    public Task<AdminDriversResponse> GetDrivers(
        [FromQuery] AdminDriverFilter filter = AdminDriverFilter.All,
        [FromQuery] Guid? cityId = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        drivers.ListAsync(filter, cityId, search, page, pageSize, cancellationToken);

    [HttpGet(ApiRoutes.Admin.DriverById)]
    public Task<AdminDriverDetailResponse> GetDriver(Guid id, CancellationToken cancellationToken) =>
        drivers.DetailAsync(id, cancellationToken);

    [HttpPost(ApiRoutes.Admin.ApproveDriver)]
    public Task<AdminDriverDetailResponse> Approve(Guid id, CancellationToken cancellationToken) =>
        drivers.ApproveAsync(id, cancellationToken);

    [HttpPost(ApiRoutes.Admin.RejectDriver)]
    public Task<AdminDriverDetailResponse> Reject(Guid id, RejectDriverRequest request, CancellationToken cancellationToken) =>
        drivers.RejectAsync(id, request.Reason, cancellationToken);

    [HttpPost(ApiRoutes.Admin.SuspendDriver)]
    public Task<AdminDriverDetailResponse> Suspend(Guid id, CancellationToken cancellationToken) =>
        drivers.SuspendAsync(id, cancellationToken);

    [HttpPost(ApiRoutes.Admin.ReactivateDriver)]
    public Task<AdminDriverDetailResponse> Reactivate(Guid id, CancellationToken cancellationToken) =>
        drivers.ReactivateAsync(id, cancellationToken);

    /// <summary>« Noter une remise d'espèces » : diminue ses espèces à reverser ; date et admin enregistrés.</summary>
    [HttpPost(ApiRoutes.Admin.DriverCashRemittances)]
    [ProducesResponseType<AdminDriverDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<AdminDriverDetailResponse> RecordCashRemittance(Guid id, RecordCashRemittanceRequest request, CancellationToken cancellationToken) =>
        drivers.RecordCashRemittanceAsync(id, request.Amount, User.GetUserId(), cancellationToken);
}
