using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Orders;

namespace api.shippingVin.light.Controllers;

/// <summary>Reçu d'une commande : client de la commande, magasin de la commande et administrateurs seulement.</summary>
[ApiController]
[Authorize(Roles = AppRoles.Client + "," + AppRoles.Store + "," + AppRoles.Admin)]
[Produces("application/json")]
[Tags("Commandes")]
public sealed class ReceiptsController(AppDbContext db) : ControllerBase
{
    /// <summary>
    /// Reçu d'une commande payée ou livrée (écran 11c) : référence, date, magasin, lignes, sous-total, livraison, total,
    /// moyen de paiement, référence de transaction. Commande d'un autre compte : 404. Pas encore payée : 409.
    /// </summary>
    [HttpGet(ApiRoutes.Orders.Receipt)]
    [ProducesResponseType<OrderReceiptResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<OrderReceiptResponse> Get(string reference, CancellationToken cancellationToken) =>
        OrderReceipts.LoadAsync(db, reference,
            new ReceiptViewer(User.GetUserId(), User.IsInRole(AppRoles.Admin), User.IsInRole(AppRoles.Store), User.IsInRole(AppRoles.Client)),
            cancellationToken);
}
