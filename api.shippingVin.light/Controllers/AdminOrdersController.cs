using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Controllers;

/// <summary>Back office, page A4 « Commandes et paiements » : toutes les commandes, détail, remboursements.</summary>
[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
[Tags("Admin · Commandes et paiements")]
public sealed class AdminOrdersController(AppDbContext db, PaymentService payments) : ControllerBase
{
    /// <summary>Tableau A4 : puces (en cours, livrées, refusées et annulées, à rembourser), ville, paiement, recherche.</summary>
    [HttpGet(ApiRoutes.Admin.Orders)]
    public Task<AdminOrdersResponse> GetOrders(
        [FromQuery] AdminOrderFilter filter = AdminOrderFilter.InProgress,
        [FromQuery] Guid? cityId = null,
        [FromQuery] PaymentMethod? paymentMethod = null,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default) =>
        AdminOrderQueries.ListAsync(db, filter, cityId, paymentMethod, search, page, pageSize, cancellationToken);

    /// <summary>Panneau de détail : client, magasin, motif, articles, tentatives de paiement et remboursement.</summary>
    [HttpGet(ApiRoutes.Admin.OrderById)]
    [ProducesResponseType<AdminOrderDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<AdminOrderDetailResponse> GetOrder(string reference, CancellationToken cancellationToken) =>
        AdminOrderQueries.DetailAsync(db, reference, cancellationToken);

    /// <summary>
    /// « Marquer comme remboursée », après le remboursement fait dans le tableau de bord de l'agrégateur :
    /// date et admin enregistrés, client prévenu. Seulement un paiement « à rembourser » (sinon 409).
    /// </summary>
    [HttpPost(ApiRoutes.Admin.RefundPayment)]
    [ProducesResponseType<AdminOrderDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<AdminOrderDetailResponse> MarkRefunded(Guid id, CancellationToken cancellationToken)
    {
        var reference = await payments.MarkRefundedAsync(id, User.GetUserId(), cancellationToken);
        return await AdminOrderQueries.DetailAsync(db, reference, cancellationToken);
    }
}
