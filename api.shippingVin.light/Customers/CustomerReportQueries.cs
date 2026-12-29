using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Customers;

namespace api.shippingVin.light.Customers;

/// <summary>Page A5 « Clients » : clients signalés, le plus récent d'abord.</summary>
public sealed class CustomerReportQueries(AppDbContext db)
{
    public const int MaxPageSize = 100;

    public async Task<PagedResponse<AdminCustomerReportItem>> ListAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = db.CustomerReports.AsNoTracking();
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(r => new AdminCustomerReportItem(
                r.Id,
                r.ClientId,
                r.Client.FullName,
                r.Client.PhoneNumber ?? "",
                r.Client.City != null ? r.Client.City.Name : null,
                r.Client.CreatedAt,
                r.Type,
                r.Comment,
                r.Order != null ? r.Order.Reference : null,
                r.IsHandled,
                r.CreatedAt))
            .ToListAsync(cancellationToken);
        return new PagedResponse<AdminCustomerReportItem>(items, page, pageSize, total);
    }
}
