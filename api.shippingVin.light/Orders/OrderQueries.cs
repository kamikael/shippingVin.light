using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

public static class OrderQueries
{
    /// <summary>
    /// « Mes commandes » : une page des commandes du client, les plus récentes d'abord, avec le motif d'un refus et
    /// l'état d'un remboursement Mobile Money.
    /// </summary>
    public static async Task<(IReadOnlyList<OrderSummaryResponse> Items, int Total)> MineAsync(
        AppDbContext db, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = db.Orders.AsNoTracking().Where(o => o.ClientId == clientId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new OrderSummaryResponse(
                o.Reference, o.Status, o.Store.Name, o.Total, o.Lines.Sum(l => l.Quantity), o.CreatedAt,
                o.PaymentMethod,
                o.RejectionReason,
                o.Payments.Any(p => p.Status == PaymentStatus.Refunded) ? PaymentStatus.Refunded
                    : o.Payments.Any(p => p.Status == PaymentStatus.RefundPending) ? PaymentStatus.RefundPending
                    : (PaymentStatus?)null))
            .ToListAsync(cancellationToken);
        return (items, total);
    }
}
