using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Admin;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Controllers;

/// <summary>Back office : données générales (compteurs de la barre latérale).</summary>
[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
[Tags("Admin")]
public sealed class AdminController(AppDbContext db, api.shippingVin.light.Offers.StoreOfferService offers) : ControllerBase
{
    /// <summary>Comptes et offres à valider. Les livreurs seront comptés avec l'Epic Livreurs.</summary>
    [HttpGet(ApiRoutes.Admin.PendingCounts)]
    public async Task<PendingCountsResponse> GetPendingCounts(CancellationToken cancellationToken)
    {
        var stores = await db.Stores.CountAsync(s => s.Status == StoreStatus.Pending, cancellationToken);
        var pendingOffers = await offers.CountPendingAsync(cancellationToken);
        return new PendingCountsResponse(stores, Drivers: 0, Offers: pendingOffers);
    }
}
