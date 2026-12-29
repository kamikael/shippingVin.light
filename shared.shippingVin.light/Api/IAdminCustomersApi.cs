using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Customers;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit de la page A5 « Clients » (back office, rôle Admin).</summary>
[Headers("Authorization: Bearer")]
public interface IAdminCustomersApi
{
    /// <summary>Clients signalés (échec de livraison pour âge…), le plus récent d'abord.</summary>
    [Get("/" + ApiRoutes.Admin.CustomerReports)]
    Task<PagedResponse<AdminCustomerReportItem>> GetReportsAsync(
        [Query] int page = 1, [Query] int pageSize = 20, CancellationToken cancellationToken = default);
}
