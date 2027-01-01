using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Products;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Drivers;

/// <summary>
/// Livreurs : inscription (« Devenir livreur »), documents et photo, interrupteur « disponible », tuiles de l'écran
/// Missions ; côté admin (A3) : liste, validation, refus, suspension, réactivation.
/// </summary>
public sealed class DriverService(AppDbContext db, AccountService accounts, Realtime.IAdminFeed adminFeed, Push.IPushService push, TimeProvider time,
    ILogger<DriverService> logger)
{
    // ---------- Livreur ----------

    /// <summary>« Devenir livreur », étape 1 : compte (rôle Livreur) et profil en attente de validation, indisponible.</summary>
    public async Task<Data.Identity.AppUser> RegisterAsync(RegisterDriverRequest request, CancellationToken cancellationToken)
    {
        var user = await RegisterAccountAsync(request, cancellationToken);
        var driver = await db.Drivers.AsNoTracking().SingleAsync(d => d.UserId == user.Id, cancellationToken);
        await NotifyAsync(driver, cancellationToken); // « À valider (n) » de la page A3
        return user;
    }

    private Task<Data.Identity.AppUser> RegisterAccountAsync(RegisterDriverRequest request, CancellationToken cancellationToken) =>
        accounts.CreateAsync(
            new NewAccount(request.FullName, request.Email, request.PhoneNumber, request.Password, request.DateOfBirth),
            AppRoles.Driver,
            user =>
            {
                db.Drivers.Add(new Driver
                {
                    UserId = user.Id,
                    CityId = request.CityId,
                    Vehicle = request.Vehicle,
                    Status = DriverStatus.Pending,
                });
                return Task.CompletedTask;
            },
            cancellationToken);

    public async Task<DriverProfileResponse> ProfileAsync(Guid userId, CancellationToken cancellationToken) =>
        ToProfile(await LoadMineAsync(userId, cancellationToken));

    /// <summary>Dépose ou remplace un document (refusé : il repasse en attente de validation).</summary>
    public async Task<DriverProfileResponse> SubmitDocumentAsync(Guid userId, SubmitDriverDocumentRequest request, CancellationToken cancellationToken)
    {
        var driver = await LoadMineAsync(userId, cancellationToken);
        var now = time.GetUtcNow().UtcDateTime;
        var existing = driver.Documents.FirstOrDefault(d => d.Type == request.Type);
        if (existing is null)
        {
            driver.Documents.Add(new DriverDocument { Type = request.Type, FileUrl = request.FileUrl, SubmittedAt = now });
        }
        else
        {
            existing.FileUrl = request.FileUrl;
            existing.SubmittedAt = now;
        }

        ResubmitIfRejected(driver);
        await db.SaveChangesAsync(cancellationToken);
        return ToProfile(driver);
    }

    public async Task<DriverProfileResponse> SetPhotoAsync(Guid userId, string photoUrl, CancellationToken cancellationToken)
    {
        var driver = await LoadMineAsync(userId, cancellationToken);
        driver.PhotoUrl = photoUrl;
        ResubmitIfRejected(driver);
        await db.SaveChangesAsync(cancellationToken);
        return ToProfile(driver);
    }

    /// <summary>Interrupteur de l'écran Missions : seulement un livreur validé.</summary>
    public async Task<DriverSummaryResponse> SetAvailabilityAsync(Guid userId, bool isAvailable, CancellationToken cancellationToken)
    {
        var driver = await LoadMineAsync(userId, cancellationToken);
        if (isAvailable && driver.Status != DriverStatus.Active)
        {
            throw ApiException.Conflict(driver.Status == DriverStatus.Suspended
                ? "Votre compte livreur est suspendu : contactez l'équipe BOIT EXPRESS."
                : "Votre compte livreur n'est pas encore validé : vous pourrez passer disponible après la validation.", "driver_not_active");
        }

        driver.IsAvailable = isAvailable;
        await db.SaveChangesAsync(cancellationToken);
        await NotifyAsync(driver, cancellationToken); // « Disponibles (12) » en direct
        return await SummaryAsync(driver, cancellationToken);
    }

    public async Task<DriverSummaryResponse> SummaryAsync(Guid userId, CancellationToken cancellationToken) =>
        await SummaryAsync(await LoadMineAsync(userId, cancellationToken), cancellationToken);

    /// <summary>Tuiles : livrées aujourd'hui (heure de sa ville) et espèces à reverser.</summary>
    private async Task<DriverSummaryResponse> SummaryAsync(Driver driver, CancellationToken cancellationToken)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(driver.City.TimeZoneId);
        var localNow = TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone);
        var startOfDay = new DateTimeOffset(localNow.Date, localNow.Offset).UtcDateTime;
        var endOfDay = startOfDay.AddDays(1);
        var deliveredToday = await db.Deliveries.CountAsync(d => d.DriverId == driver.Id && d.Status == DeliveryStatus.Delivered
            && d.DeliveredAt >= startOfDay && d.DeliveredAt < endOfDay, cancellationToken);
        return new DriverSummaryResponse(deliveredToday, driver.CashToRemit, driver.IsAvailable);
    }

    // ---------- Admin (A3) ----------

    public async Task<AdminDriversResponse> ListAsync(
        AdminDriverFilter filter, Guid? cityId, string? search, int page, int pageSize, CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var scope = db.Drivers.AsNoTracking();
        if (cityId is { } city)
        {
            scope = scope.Where(d => d.CityId == city);
        }

        foreach (var pattern in ProductQueries.WordPatterns(search))
        {
            scope = db.Database.IsNpgsql()
                ? scope.Where(d => EF.Functions.ILike(SearchFunctions.Unaccent(d.User.FullName), pattern, @"\")
                    || EF.Functions.ILike(d.User.PhoneNumber!, pattern, @"\"))
                : scope.Where(d => EF.Functions.Like(SearchFunctions.Unaccent(d.User.FullName), pattern, @"\")
                    || EF.Functions.Like(d.User.PhoneNumber!, pattern, @"\"));
        }

        var counts = new AdminDriverCounts(
            await scope.CountAsync(cancellationToken),
            await Filter(scope, AdminDriverFilter.Pending).CountAsync(cancellationToken),
            await Filter(scope, AdminDriverFilter.Available).CountAsync(cancellationToken),
            await Filter(scope, AdminDriverFilter.OnMission).CountAsync(cancellationToken),
            await Filter(scope, AdminDriverFilter.Suspended).CountAsync(cancellationToken));

        var query = Filter(scope, filter);
        var total = await query.CountAsync(cancellationToken);
        var drivers = await query
            .OrderBy(d => d.Status == DriverStatus.Pending ? 0 : 1) // à valider d'abord
            .ThenByDescending(d => d.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(d => d.User)
            .Include(d => d.City)
            .ToListAsync(cancellationToken);

        return new AdminDriversResponse(new PagedResponse<AdminDriverListItem>(drivers.Select(Item).ToList(), page, pageSize, total), counts);
    }

    public async Task<AdminDriverDetailResponse> DetailAsync(Guid id, CancellationToken cancellationToken) =>
        await ToDetailWithRemittancesAsync(await LoadAsync(id, cancellationToken), cancellationToken);

    private async Task<AdminDriverDetailResponse> ToDetailWithRemittancesAsync(Driver driver, CancellationToken cancellationToken)
    {
        var remittances = await db.CashRemittances.AsNoTracking().Where(r => r.DriverId == driver.Id)
            .OrderByDescending(r => r.ReceivedAt).Take(10)
            .Select(r => new CashRemittanceResponse(r.Id, r.Amount, r.ReceivedAt, r.ReceivedBy.FullName))
            .ToListAsync(cancellationToken);
        return ToDetail(driver) with { Remittances = remittances };
    }

    /// <summary>Valide : photo et documents exigés pour son véhicule.</summary>
    public async Task<AdminDriverDetailResponse> ApproveAsync(Guid id, CancellationToken cancellationToken)
    {
        var driver = await LoadAsync(id, cancellationToken);
        EnsureStatus(driver, "valider", DriverStatus.Pending, DriverStatus.Rejected);
        var missing = Missing(driver).Select(DriverDocuments.Label).ToList();
        if (driver.PhotoUrl is null)
        {
            missing.Insert(0, "photo");
        }

        if (missing.Count > 0)
        {
            throw ApiException.Conflict($"Pièces manquantes : {string.Join(", ", missing)}.", "documents_missing");
        }

        driver.Status = DriverStatus.Active;
        driver.RejectionReason = null;
        driver.ValidatedAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Livreur {LivreurId} validé", driver.Id);
        await NotifyAsync(driver, cancellationToken);
        await push.SendAsync(driver.UserId, Push.AccountPushes.DriverApproved.Title, Push.AccountPushes.DriverApproved.Body, Push.AccountPushes.DriverApproved.Data);
        return ToDetail(driver);
    }

    public async Task<AdminDriverDetailResponse> RejectAsync(Guid id, string reason, CancellationToken cancellationToken)
    {
        var driver = await LoadAsync(id, cancellationToken);
        EnsureStatus(driver, "refuser", DriverStatus.Pending);
        driver.Status = DriverStatus.Rejected;
        driver.RejectionReason = reason.Trim();
        driver.IsAvailable = false;
        await db.SaveChangesAsync(cancellationToken);
        await NotifyAsync(driver, cancellationToken);
        await push.SendAsync(driver.UserId, Push.AccountPushes.DriverRejected.Title, Push.AccountPushes.DriverRejected.Body, Push.AccountPushes.DriverRejected.Data);
        return ToDetail(driver);
    }

    /// <summary>Suspend : plus disponible, plus de missions (une mission en cours reste à terminer).</summary>
    public async Task<AdminDriverDetailResponse> SuspendAsync(Guid id, CancellationToken cancellationToken)
    {
        var driver = await LoadAsync(id, cancellationToken);
        EnsureStatus(driver, "suspendre", DriverStatus.Active);
        driver.Status = DriverStatus.Suspended;
        driver.IsAvailable = false;
        await db.SaveChangesAsync(cancellationToken);
        await NotifyAsync(driver, cancellationToken);
        return ToDetail(driver);
    }

    public async Task<AdminDriverDetailResponse> ReactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        var driver = await LoadAsync(id, cancellationToken);
        EnsureStatus(driver, "réactiver", DriverStatus.Suspended);
        driver.Status = DriverStatus.Active;
        await db.SaveChangesAsync(cancellationToken);
        await NotifyAsync(driver, cancellationToken);
        return ToDetail(driver);
    }

    /// <summary>
    /// « Noter une remise d'espèces » : argent rendu par le livreur. Au plus ce qu'il doit ; si ses espèces ont changé
    /// entre-temps (livraison, autre admin), rien n'est enregistré (409) : l'admin relit et recommence.
    /// </summary>
    public async Task<AdminDriverDetailResponse> RecordCashRemittanceAsync(Guid id, decimal amount, Guid adminId, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var current = await db.Drivers.Where(d => d.Id == id).Select(d => (decimal?)d.CashToRemit).SingleOrDefaultAsync(cancellationToken)
                ?? throw ApiException.NotFound("Livreur introuvable.", "driver_not_found");
            if (amount > current)
            {
                throw ApiException.Conflict($"Ce livreur doit {current:N0} FCFA : la remise ne peut pas dépasser ce montant.", "cash_amount_too_high");
            }

            var now = time.GetUtcNow().UtcDateTime;
            // Mise à jour seulement si le montant dû n'a pas bougé depuis la lecture : pas de double comptage.
            var updated = await db.Drivers.Where(d => d.Id == id && d.CashToRemit == current)
                .ExecuteUpdateAsync(u => u.SetProperty(d => d.CashToRemit, current - amount).SetProperty(d => d.UpdatedAt, now), cancellationToken);
            if (updated == 0)
            {
                throw ApiException.Conflict("Les espèces de ce livreur viennent de changer : rechargez puis recommencez.", "cash_changed");
            }

            db.CashRemittances.Add(new CashRemittance { DriverId = id, Amount = amount, ReceivedById = adminId, ReceivedAt = now });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });

        db.ChangeTracker.Clear();
        var driver = await LoadAsync(id, cancellationToken);
        logger.LogInformation("Remise d'espèces de {Montant} FCFA du livreur {LivreurId} notée par {AdminId}", amount, id, adminId);
        await NotifyAsync(driver, cancellationToken);
        return await ToDetailWithRemittancesAsync(driver, cancellationToken);
    }

    // ---------- Outils ----------

    private Task NotifyAsync(Driver driver, CancellationToken cancellationToken) =>
        adminFeed.DriverChangedAsync(new DriverChangedEvent(driver.Id, driver.Status, driver.IsAvailable, driver.IsOnMission), cancellationToken);

    private static IQueryable<Driver> Filter(IQueryable<Driver> drivers, AdminDriverFilter filter) => filter switch
    {
        AdminDriverFilter.Pending => drivers.Where(d => d.Status == DriverStatus.Pending),
        AdminDriverFilter.Available => drivers.Where(d => d.Status == DriverStatus.Active && d.IsAvailable && !d.IsOnMission),
        AdminDriverFilter.OnMission => drivers.Where(d => d.IsOnMission),
        AdminDriverFilter.Suspended => drivers.Where(d => d.Status == DriverStatus.Suspended),
        _ => drivers,
    };

    private static void EnsureStatus(Driver driver, string action, params DriverStatus[] allowed)
    {
        if (!allowed.Contains(driver.Status))
        {
            throw ApiException.Conflict($"Impossible de {action} ce livreur dans son état actuel.", "invalid_driver_status");
        }
    }

    /// <summary>Après un refus, renvoyer une pièce remet la demande en vérification.</summary>
    private static void ResubmitIfRejected(Driver driver)
    {
        if (driver.Status == DriverStatus.Rejected)
        {
            driver.Status = DriverStatus.Pending;
        }
    }

    private async Task<Driver> LoadMineAsync(Guid userId, CancellationToken cancellationToken) =>
        await db.Drivers.Include(d => d.User).Include(d => d.City).Include(d => d.Documents)
            .SingleOrDefaultAsync(d => d.UserId == userId, cancellationToken)
        ?? throw ApiException.NotFound("Aucun profil livreur n'est associé à ce compte.", "driver_not_found");

    private async Task<Driver> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Drivers.Include(d => d.User).Include(d => d.City).Include(d => d.Documents)
            .SingleOrDefaultAsync(d => d.Id == id, cancellationToken)
        ?? throw ApiException.NotFound("Livreur introuvable.", "driver_not_found");

    private static IReadOnlyList<DriverDocumentType> Missing(Driver driver) =>
        DriverDocuments.RequiredFor(driver.Vehicle).Except(driver.Documents.Select(d => d.Type)).ToList();

    private static DriverProfileResponse ToProfile(Driver d) => new(
        d.Id, d.User.FullName, d.User.PhoneNumber, d.CityId, d.City.Name, d.Vehicle, d.PhotoUrl, d.Status, d.RejectionReason,
        d.IsAvailable, d.IsOnMission,
        d.Documents.OrderBy(doc => doc.Type).Select(doc => new DriverDocumentResponse(doc.Type, doc.SubmittedAt)).ToList(), // sans le fichier
        Missing(d), d.CreatedAt, d.ValidatedAt);

    private static AdminDriverListItem Item(Driver d) => new(
        d.Id, d.User.FullName, d.User.PhoneNumber, d.City.Name, d.Vehicle, d.PhotoUrl, d.Status, d.IsAvailable, d.IsOnMission,
        d.CashToRemit, d.DeliveriesCount, d.CreatedAt, d.ValidatedAt);

    private static AdminDriverDetailResponse ToDetail(Driver d) => new(
        Item(d), d.User.Email, d.User.DateOfBirth, d.RejectionReason,
        d.Documents.OrderBy(doc => doc.Type).Select(doc => new AdminDriverDocumentResponse(doc.Type, doc.FileUrl, doc.SubmittedAt)).ToList(),
        Missing(d));
}
