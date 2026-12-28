using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Products;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

/// <summary>Page A4 « Commandes et paiements » : toutes les commandes, filtres, compteurs, détail.</summary>
public static class AdminOrderQueries
{
    private static readonly OrderStatus[] StoppedStatuses =
        [OrderStatus.RejectedByStore, OrderStatus.Cancelled, OrderStatus.Expired, OrderStatus.DeliveryFailed];

    public static async Task<AdminOrdersResponse> ListAsync(
        AppDbContext db,
        AdminOrderFilter filter,
        Guid? cityId,
        PaymentMethod? paymentMethod,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        // Ville, paiement et recherche s'appliquent aussi aux compteurs des puces.
        var scope = db.Orders.AsNoTracking();
        if (cityId is { } city)
        {
            scope = scope.Where(o => o.Store.CityId == city);
        }

        if (paymentMethod is { } method)
        {
            scope = scope.Where(o => o.PaymentMethod == method);
        }

        foreach (var pattern in ProductQueries.WordPatterns(search))
        {
            scope = db.Database.IsNpgsql()
                ? scope.Where(o => EF.Functions.ILike(o.Reference, pattern, @"\")
                    || EF.Functions.ILike(SearchFunctions.Unaccent(o.Client.FullName), pattern, @"\"))
                : scope.Where(o => EF.Functions.Like(o.Reference, pattern, @"\")
                    || EF.Functions.Like(SearchFunctions.Unaccent(o.Client.FullName), pattern, @"\"));
        }

        var counts = new AdminOrderCounts(
            await Filter(scope, AdminOrderFilter.InProgress).CountAsync(cancellationToken),
            await Filter(scope, AdminOrderFilter.Delivered).CountAsync(cancellationToken),
            await Filter(scope, AdminOrderFilter.Stopped).CountAsync(cancellationToken),
            await Filter(scope, AdminOrderFilter.ToRefund).CountAsync(cancellationToken));

        var query = Filter(scope, filter);
        var total = await query.CountAsync(cancellationToken);
        var orders = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(o => o.Client)
            .Include(o => o.Store).ThenInclude(s => s.City)
            .Include(o => o.Deliveries).ThenInclude(d => d.Driver).ThenInclude(d => d.User)
            .Include(o => o.Payments)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        return new AdminOrdersResponse(new PagedResponse<AdminOrderListItem>(orders.Select(Item).ToList(), page, pageSize, total), counts);
    }

    public static async Task<AdminOrderDetailResponse> DetailAsync(AppDbContext db, string reference, CancellationToken cancellationToken)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(o => o.Client)
            .Include(o => o.Store).ThenInclude(s => s.City)
            .Include(o => o.Deliveries).ThenInclude(d => d.Driver).ThenInclude(d => d.User)
            .Include(o => o.Lines)
            .Include(o => o.Payments).ThenInclude(p => p.RefundedBy)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.Reference == reference, cancellationToken)
            ?? throw ApiException.NotFound("Commande introuvable.", "order_not_found");

        return new AdminOrderDetailResponse(
            Item(order),
            order.Client.PhoneNumber,
            order.Store.PhoneNumber,
            order.RejectionReason,
            order.Lines.OrderBy(l => l.ProductName)
                .Select(l => new OrderLineResponse(l.ProductId, l.ProductName, l.UnitPrice, l.Quantity, l.LineTotal)).ToList(),
            order.Subtotal,
            order.DeliveryFee,
            order.Payments.OrderByDescending(p => p.CreatedAt).Select(p => new AdminPaymentResponse(
                p.Id, p.Method, p.Amount, p.Status, p.ProviderReference, p.ErrorMessage, p.CreatedAt, p.ConfirmedAt,
                p.RefundedAt, p.RefundedBy?.FullName)).ToList());
    }

    /// <summary>
    /// Paiement de la commande vu par l'admin : à rembourser / remboursé en priorité, puis payé, puis la dernière
    /// tentative Mobile Money (en attente de validation, refusée…), sinon « à venir ».
    /// </summary>
    public static PaymentStatus PaymentStatusOf(Order order)
    {
        if (order.Payments.Any(p => p.Status == PaymentStatus.RefundPending))
        {
            return PaymentStatus.RefundPending;
        }

        if (order.Payments.Any(p => p.Status == PaymentStatus.Refunded))
        {
            return PaymentStatus.Refunded;
        }

        if (order.PaidAt is not null)
        {
            return PaymentStatus.Paid;
        }

        return order.Payments.MaxBy(p => p.CreatedAt)?.Status ?? PaymentStatus.Pending;
    }

    private static IQueryable<Order> Filter(IQueryable<Order> orders, AdminOrderFilter filter) => filter switch
    {
        AdminOrderFilter.Delivered => orders.Where(o => o.Status == OrderStatus.Delivered),
        AdminOrderFilter.Stopped => orders.Where(o => StoppedStatuses.Contains(o.Status)),
        AdminOrderFilter.ToRefund => orders.Where(o => o.Payments.Any(p => p.Status == PaymentStatus.RefundPending)),
        _ => orders.Where(o => o.Status != OrderStatus.Delivered && !StoppedStatuses.Contains(o.Status)),
    };

    private static AdminOrderListItem Item(Order o) => new(
        o.Reference,
        o.CreatedAt,
        StoreOrderQueries.ShortName(o.Client.FullName),
        o.Store.Name,
        o.Store.City.Name,
        o.Driver is null ? null : StoreOrderQueries.ShortName(o.Driver.User.FullName),
        o.Total,
        o.PaymentMethod,
        PaymentStatusOf(o),
        o.Status);
}
