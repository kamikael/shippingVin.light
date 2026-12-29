using api.shippingVin.light.Auth;
using api.shippingVin.light.Customers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Customers;

namespace api.shippingVin.light.Controllers;

/// <summary>Back office, page A5 « Clients » : clients signalés (échec de livraison pour âge…).</summary>
[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
[Tags("Admin · Clients")]
public sealed class AdminCustomersController(CustomerReportQueries reports) : ControllerBase
{
    /// <summary>Clients signalés, le plus récent d'abord.</summary>
    [HttpGet(ApiRoutes.Admin.CustomerReports)]
    public Task<PagedResponse<AdminCustomerReportItem>> GetReports(
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken cancellationToken = default) =>
        reports.ListAsync(page, pageSize, cancellationToken);
}
