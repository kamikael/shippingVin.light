using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

/// <summary>Commandes vues par le magasin : accueil, onglets, détail. Toujours limitées au magasin connecté.</summary>
public static class StoreOrderQueries
{
    public const int DoneTabSize = 50;
    public const int ToAcceptNowSize = 5;

    private static readonly OrderStatus[] InProgressStatuses =
    [
        OrderStatus.AcceptedByStore, OrderStatus.AwaitingPayment, OrderStatus.PaymentReview, OrderStatus.Paid,
        OrderStatus.Preparing, OrderStatus.ReadyForPickup, OrderStatus.InDelivery,
    ];

    private static readonly OrderStatus[] SoldStatuses =
        [OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.ReadyForPickup, OrderStatus.InDelivery, OrderStatus.Delivered];

    private static readonly OrderStatus[] StoppedStatuses =
        [OrderStatus.RejectedByStore, OrderStatus.Cancelled, OrderStatus.Expired];

    public static async Task<StoreOrderListResponse> ListAsync(AppDbContext db, Guid storeId, StoreOrderTab tab, CancellationToken cancellationToken)
    {
        var orders = db.Orders.AsNoTracking().Where(o => o.StoreId == storeId);
        var newCount = await orders.CountAsync(o => o.Status == OrderStatus.Placed, cancellationToken);
        var inProgressCount = await orders.CountAsync(o => InProgressStatuses.Contains(o.Status), cancellationToken);

        var query = tab switch
        {
            StoreOrderTab.New => orders.Where(o => o.Status == OrderStatus.Placed).OrderBy(o => o.CreatedAt), // la plus ancienne d'abord
            StoreOrderTab.InProgress => orders.Where(o => InProgressStatuses.Contains(o.Status)).OrderBy(o => o.CreatedAt),
            _ => orders.Where(o => !InProgressStatuses.Contains(o.Status) && o.Status != OrderStatus.Placed)
                .OrderByDescending(o => o.CreatedAt).Take(DoneTabSize),
        };

        return new StoreOrderListResponse(await SummariesAsync(query, cancellationToken), newCount, inProgressCount);
    }

    public static async Task<StoreOrderDetailResponse> DetailAsync(AppDbContext db, Guid storeId, string reference, CancellationToken cancellationToken)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(o => o.Lines).ThenInclude(l => l.Product)
            .Include(o => o.Client)
            .Include(o => o.Deliveries).ThenInclude(d => d.Driver).ThenInclude(d => d.User)
            .Include(o => o.Store).ThenInclude(s => s.City)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.Reference == reference && o.StoreId == storeId, cancellationToken)
            ?? throw ApiException.NotFound("Commande introuvable.", "order_not_found");

        var summary = Summary(order, withStock: true);
        return new StoreOrderDetailResponse(
            summary,
            ShortName(order.Client.FullName),
            order.Store.City.Name,
            order.RejectionReason,
            CanAccept: order.Status == OrderStatus.Placed,
            CanReject: order.Status == OrderStatus.Placed,
            CanMarkReady: order.Status == OrderStatus.Preparing);
    }

    /// <summary>Tuiles du jour : la journée est celle de la ville du magasin (Douala : UTC+1).</summary>
    public static async Task<StoreDashboardResponse> DashboardAsync(AppDbContext db, Guid storeId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var store = await db.Stores.AsNoTracking().Include(s => s.City)
            .SingleAsync(s => s.Id == storeId, cancellationToken);

        var zone = TimeZoneInfo.FindSystemTimeZoneById(store.City.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(now, zone);
        var startOfDay = new DateTimeOffset(localNow.Date, localNow.Offset).UtcDateTime;
        var endOfDay = startOfDay.AddDays(1);

        var today = db.Orders.AsNoTracking()
            .Where(o => o.StoreId == storeId && o.CreatedAt >= startOfDay && o.CreatedAt < endOfDay);
        var ordersToday = await today.CountAsync(o => !StoppedStatuses.Contains(o.Status), cancellationToken);
        var sold = await today.Where(o => SoldStatuses.Contains(o.Status))
            .Select(o => new { o.Subtotal, o.CommissionAmount })
            .ToListAsync(cancellationToken); // somme en mémoire : SQLite ne sait pas additionner des decimal
        var toAccept = await db.Orders.CountAsync(o => o.StoreId == storeId && o.Status == OrderStatus.Placed, cancellationToken);

        var toAcceptNow = await SummariesAsync(
            db.Orders.AsNoTracking().Where(o => o.StoreId == storeId && o.Status == OrderStatus.Placed)
                .OrderBy(o => o.CreatedAt).Take(ToAcceptNowSize),
            cancellationToken);

        var sales = sold.Sum(o => o.Subtotal);
        return new StoreDashboardResponse(
            store.Name, store.LogoUrl, store.Address, store.City.Name, store.IsAcceptingOrders,
            ordersToday, toAccept, sales, sales - sold.Sum(o => o.CommissionAmount), toAcceptNow);
    }

    /// <summary>« Paul M. » : prénom et initiale (le magasin ne voit pas le nom complet du client).</summary>
    public static string ShortName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "Client",
            1 => parts[0],
            _ => $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.",
        };
    }

    private static async Task<IReadOnlyList<StoreOrderSummaryResponse>> SummariesAsync(IQueryable<Order> query, CancellationToken cancellationToken)
    {
        var orders = await query
            .Include(o => o.Lines)
            .Include(o => o.Deliveries).ThenInclude(d => d.Driver).ThenInclude(d => d.User)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        return orders.Select(o => Summary(o, withStock: false)).ToList();
    }

    private static StoreOrderSummaryResponse Summary(Order o, bool withStock) => new(
        o.Reference,
        o.Status,
        o.PaymentMethod,
        o.CreatedAt,
        o.Lines.Sum(l => l.Quantity),
        o.Subtotal,
        o.Subtotal - o.CommissionAmount,
        o.Lines.OrderBy(l => l.ProductName)
            .Select(l => new StoreOrderLineResponse(l.ProductId, l.ProductName, l.Quantity, l.UnitPrice, l.LineTotal, withStock ? l.Product.Stock : null))
            .ToList(),
        o.Driver is null ? null : ShortName(o.Driver.User.FullName),
        o.PaidAt);
}
