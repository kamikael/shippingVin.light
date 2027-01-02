using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Orders;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Drivers;

/// <summary>
/// Missions du livreur connecté (écrans « Missions disponibles » et « Mission en cours ») : une mission est une commande
/// vue par le livreur. Proposée = acceptée par un magasin de sa ville (ou reproposée après l'abandon d'un autre livreur),
/// sans livraison en cours (seulement s'il est validé et disponible, et jamais une mission qu'il a abandonnée) ; en cours /
/// terminée = commande dont il a (eu) la livraison.
/// </summary>
public sealed class MissionService(AppDbContext db, OrderService orders, TimeProvider time)
{
    private static readonly DeliveryStatus[] Finished = [DeliveryStatus.Delivered, DeliveryStatus.Failed, DeliveryStatus.Abandoned];

    public async Task<DriverMissionsResponse> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        var driver = await LoadDriverAsync(userId, cancellationToken);

        IReadOnlyList<MissionSummaryResponse> offered = [];
        if (driver is { Status: DriverStatus.Active, IsAvailable: true })
        {
            offered = (await WithDetails(Offered(driver)).OrderBy(o => o.StoreAcceptedAt).ToListAsync(cancellationToken))
                .Select(o => Summary(o, driver)).ToList();
        }

        var current = await WithDetails(db.Orders.Where(o => o.Deliveries.Any(d => d.DriverId == driver.Id && Delivery.InProgress.Contains(d.Status))))
            .OrderBy(o => o.DriverAcceptedAt).ToListAsync(cancellationToken);

        var (start, end) = Today(driver);
        var done = await WithDetails(db.Orders.Where(o => o.Deliveries.Any(d => d.DriverId == driver.Id && Finished.Contains(d.Status)
                && d.UpdatedAt >= start && d.UpdatedAt < end)))
            .OrderByDescending(o => o.UpdatedAt).ToListAsync(cancellationToken);

        return new DriverMissionsResponse(offered, current.Select(o => Summary(o, driver)).ToList(), done.Select(o => Summary(o, driver)).ToList());
    }

    /// <summary>Détail : mission proposée dans sa ville (s'il peut la prendre) ou dont il a la livraison ; sinon 404.</summary>
    public async Task<MissionDetailResponse> DetailAsync(Guid userId, string reference, CancellationToken cancellationToken)
    {
        var driver = await LoadDriverAsync(userId, cancellationToken);
        return Detail(await LoadVisibleAsync(driver, reference, cancellationToken), driver);
    }

    /// <summary>« Accepter la mission » : premier arrivé gagne (409 « mission_taken » pour les autres).</summary>
    public async Task<MissionDetailResponse> AcceptAsync(Guid userId, string reference, CancellationToken cancellationToken)
    {
        var driver = await LoadDriverAsync(userId, cancellationToken);
        // Commande d'une autre ville : 404 (la mission n'existe pas pour lui). Déjà prise : 409 par AcceptByDriverAsync.
        var sameCity = await db.Orders.AnyAsync(o => o.Reference == reference && o.Store.CityId == driver.CityId, cancellationToken);
        if (!sameCity)
        {
            throw ApiException.NotFound("Mission introuvable.", "mission_not_found");
        }

        await orders.AcceptByDriverAsync(reference, driver.Id, cancellationToken);
        return await DetailAsync(userId, reference, cancellationToken);
    }

    /// <summary>« Je ne peux plus faire cette mission » (avant la récupération) : reproposée aux autres livreurs.</summary>
    public async Task<MissionDetailResponse> AbandonAsync(Guid userId, string reference, MissionAbandonReason reason, CancellationToken cancellationToken)
    {
        var driver = await LoadDriverAsync(userId, cancellationToken);
        await orders.AbandonMissionAsync(reference, driver.Id, reason, cancellationToken);
        return await DetailAsync(userId, reference, cancellationToken);
    }

    /// <summary>« J'ai récupéré la commande » : en cours de livraison ; client et magasin prévenus.</summary>
    public async Task<MissionDetailResponse> PickUpAsync(Guid userId, string reference, CancellationToken cancellationToken)
    {
        var driver = await LoadDriverAsync(userId, cancellationToken);
        await orders.PickUpAsync(reference, driver.Id, cancellationToken);
        return await DetailAsync(userId, reference, cancellationToken);
    }

    /// <summary>« Confirmer la remise » : contrôle d'âge obligatoire (400 sinon) ; livrée, compteur +1, espèces à reverser.</summary>
    public async Task<MissionDetailResponse> DeliverAsync(Guid userId, string reference, DeliverMissionRequest request, CancellationToken cancellationToken)
    {
        var driver = await LoadDriverAsync(userId, cancellationToken);
        await orders.ConfirmDeliveryAsync(reference, driver.Id, request, cancellationToken);
        return await DetailAsync(userId, reference, cancellationToken);
    }

    /// <summary>« Signaler un échec de livraison » : commande échouée, colis rapporté au magasin.</summary>
    public async Task<MissionDetailResponse> FailAsync(Guid userId, string reference, DeliveryFailureReason reason, CancellationToken cancellationToken)
    {
        var driver = await LoadDriverAsync(userId, cancellationToken);
        await orders.FailDeliveryAsync(reference, driver.Id, reason, cancellationToken);
        return await DetailAsync(userId, reference, cancellationToken);
    }

    private IQueryable<Order> Offered(Driver driver) => db.Orders.Where(o => OrderStateMachine.Offerable.Contains(o.Status)
        && o.Store.CityId == driver.CityId
        && !o.Deliveries.Any(d => Delivery.InProgress.Contains(d.Status) || d.DriverId == driver.Id));

    private async Task<Order> LoadVisibleAsync(Driver driver, string reference, CancellationToken cancellationToken)
    {
        var order = await WithDetails(db.Orders.Where(o => o.Reference == reference)).SingleOrDefaultAsync(cancellationToken);
        var offered = order is not null && driver is { Status: DriverStatus.Active }
            && OrderStateMachine.Offerable.Contains(order.Status) && order.Store.CityId == driver.CityId
            && !order.Deliveries.Any(d => d.IsInProgress || d.DriverId == driver.Id);
        var his = order?.Deliveries.Any(d => d.DriverId == driver.Id) == true;
        return offered || his ? order! : throw ApiException.NotFound("Mission introuvable.", "mission_not_found");
    }

    private IQueryable<Order> WithDetails(IQueryable<Order> orders) => orders.AsNoTracking()
        .Include(o => o.Lines).ThenInclude(l => l.Product)
        .Include(o => o.Store)
        .Include(o => o.Client)
        .Include(o => o.Deliveries)
        .AsSplitQuery();

    private async Task<Driver> LoadDriverAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Drivers.AsNoTracking().Include(d => d.City).SingleOrDefaultAsync(d => d.UserId == userId, cancellationToken)
        ?? throw ApiException.NotFound("Aucun profil livreur n'est associé à ce compte.", "driver_not_found");

    private (DateTime Start, DateTime End) Today(Driver driver)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(driver.City.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone);
        var start = new DateTimeOffset(localNow.Date, localNow.Offset).UtcDateTime;
        return (start, start.AddDays(1));
    }

    private static MissionSummaryResponse Summary(Order o, Driver driver)
    {
        var mine = o.Deliveries.Where(d => d.DriverId == driver.Id).MaxBy(d => d.AcceptedAt);
        var state = mine is null ? MissionState.Offered : mine.IsInProgress ? MissionState.Current : MissionState.Done;
        return new MissionSummaryResponse(
            o.Reference, state, o.Status, mine?.Status, o.Store.Name, o.Store.Address,
            IsReady: o.Status == OrderStatus.ReadyForPickup,
            DeliveryArea: o.DeliveryLandmark,
            ItemCount: o.Lines.Sum(l => l.Quantity),
            CashToCollect: OrderStateMachine.CashToCollect(o),
            IsPaid: OrderStateMachine.IsMobileMoney(o.PaymentMethod) && o.PaidAt is not null,
            o.PaymentMethod,
            DriverEarning: mine?.DriverEarning ?? o.DeliveryFee,
            mine?.AcceptedAt,
            ReadyBy: o.ReadyAt
                ?? (DeliveryEstimate.PreparationStart(o.PaymentMethod, o.PaidAt, o.DriverAcceptedAt) ?? o.StoreAcceptedAt)
                    ?.AddMinutes(o.Store.AveragePreparationMinutes));
    }

    private static MissionDetailResponse Detail(Order o, Driver driver)
    {
        var summary = Summary(o, driver);
        var accepted = summary.State != MissionState.Offered; // avant d'accepter : ni téléphone ni position exacte du client
        return new MissionDetailResponse(
            summary,
            o.Store.Address,
            o.Store.PhoneNumber,
            o.Store.Latitude,
            o.Store.Longitude,
            accepted ? ShortName(o.Client.FullName) : null,
            accepted ? o.DeliveryPhone : null,
            accepted ? o.DeliveryLatitude : null,
            accepted ? o.DeliveryLongitude : null,
            o.DeliveryLandmark,
            o.Lines.OrderBy(l => l.ProductName).Select(l => new MissionLineResponse(l.ProductName, l.Quantity, l.Product.VolumeCl)).ToList());
    }

    /// <summary>« Aïcha Ngono » → « Aïcha N. ».</summary>
    public static string ShortName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 ? fullName.Trim() : $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.";
    }
}
