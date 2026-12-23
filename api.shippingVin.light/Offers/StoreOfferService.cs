using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Observability;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Offers;

/// <summary>
/// Offres de la semaine : le magasin envoie, remplace ou retire sa demande ; l'admin la valide ou la refuse ;
/// l'accueil client affiche les offres validées et en cours des magasins visibles de la ville.
/// « Aujourd'hui » est la date de la ville du magasin, jamais celle du serveur.
/// </summary>
public sealed class StoreOfferService(AppDbContext db, TimeProvider time, ILogger<StoreOfferService> logger)
{
    private const int MaxPageSize = 50;

    /// <summary>Fuseau du back office (compteur « à valider ») : toutes les villes actuelles sont au Cameroun.</summary>
    private const string PlatformTimeZoneId = "Africa/Douala";

    // ---------- Espace magasin ----------

    public async Task<MyStoreOfferResponse> GetMineAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var store = await LoadMyStoreAsync(ownerId, cancellationToken);
        var offer = await db.StoreOffers.AsNoTracking().SingleOrDefaultAsync(o => o.StoreId == store.Id, cancellationToken);
        return ToMine(offer, Today(store.TimeZoneId));
    }

    /// <summary>Envoie la demande ; une offre déjà validée qui est modifiée repart en validation (masquée en attendant).</summary>
    public async Task<MyStoreOfferResponse> SaveMineAsync(Guid ownerId, SaveStoreOfferRequest request, CancellationToken cancellationToken)
    {
        var store = await LoadMyStoreAsync(ownerId, cancellationToken);
        var today = Today(store.TimeZoneId);

        if (request.EndsOn < today)
        {
            throw ApiException.BadRequest("La date de fin est déjà passée.", "offer_end_in_past");
        }

        if (request.EndsOn > StoreOfferRules.MaxEndsOn(today))
        {
            throw ApiException.BadRequest(
                $"Une offre dure au plus {StoreOfferRules.MaxDays} jours : dernier jour possible le {StoreOfferRules.MaxEndsOn(today):dd/MM/yyyy}.",
                "offer_too_long");
        }

        var offer = await db.StoreOffers.SingleOrDefaultAsync(o => o.StoreId == store.Id, cancellationToken);
        if (offer is null)
        {
            offer = new StoreOffer { StoreId = store.Id };
            db.StoreOffers.Add(offer);
        }

        offer.Title = request.Title.Trim();
        offer.Details = string.IsNullOrWhiteSpace(request.Details) ? null : request.Details.Trim();
        offer.EndsOn = request.EndsOn;
        offer.Status = OfferStatus.Pending;
        offer.SubmittedAt = time.GetUtcNow().UtcDateTime;
        offer.RejectionReason = null;
        offer.ReviewedAt = null;
        offer.ReviewedById = null;

        await db.SaveChangesAsync(cancellationToken);
        logger.OfferSubmitted(offer.Id, store.Id);
        return ToMine(offer, today);
    }

    public async Task<MyStoreOfferResponse> DeleteMineAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var store = await LoadMyStoreAsync(ownerId, cancellationToken);
        await db.StoreOffers.Where(o => o.StoreId == store.Id).ExecuteDeleteAsync(cancellationToken);
        return ToMine(null, Today(store.TimeZoneId));
    }

    // ---------- Accueil client ----------

    /// <summary>
    /// Carrousel de l'accueil : offres validées et en cours des magasins visibles de la ville, celles qui finissent
    /// bientôt d'abord.
    /// </summary>
    public async Task<IReadOnlyList<StoreOfferCard>> ListForCityAsync(Guid cityId, CancellationToken cancellationToken)
    {
        var timeZoneId = await db.Cities.Where(c => c.Id == cityId).Select(c => c.TimeZoneId).SingleOrDefaultAsync(cancellationToken);
        if (timeZoneId is null)
        {
            return [];
        }

        var today = Today(timeZoneId);
        var rows = await db.StoreOffers.AsNoTracking()
            .Where(o => o.Status == OfferStatus.Approved && o.EndsOn >= today && o.Store.Cities.Any(c => c.CityId == cityId))
            .Where(o => db.Stores.VisibleToPublic().Any(s => s.Id == o.StoreId))
            .OrderBy(o => o.EndsOn).ThenByDescending(o => o.ReviewedAt)
            .Take(StoreOfferRules.MaxOnHome)
            .Select(o => new { o.StoreId, o.Store.Name, o.Store.LogoUrl, o.Title, o.Details, o.EndsOn })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new StoreOfferCard(r.StoreId, r.Name, r.LogoUrl, r.Title, r.Details, r.EndsOn, StoreOfferRules.EndsText(r.EndsOn, today)))
            .ToList();
    }

    // ---------- Back office ----------

    /// <summary>Demandes à valider d'abord (les plus anciennes en premier), puis les décisions les plus récentes.</summary>
    public async Task<AdminOffersResponse> ListForAdminAsync(OfferStatus? status, int page, int pageSize, CancellationToken cancellationToken)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var today = Today(PlatformTimeZoneId);

        var byStatus = await db.StoreOffers.AsNoTracking()
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, cancellationToken);
        var counts = new AdminOfferCounts(
            byStatus.Values.Sum(),
            byStatus.GetValueOrDefault(OfferStatus.Pending),
            byStatus.GetValueOrDefault(OfferStatus.Approved),
            byStatus.GetValueOrDefault(OfferStatus.Rejected));

        var query = db.StoreOffers.AsNoTracking();
        if (status is not null)
        {
            query = query.Where(o => o.Status == status);
        }

        var total = status is null ? counts.All : byStatus.GetValueOrDefault(status.Value);
        var rows = await query
            .OrderBy(o => o.Status == OfferStatus.Pending ? 0 : 1)
            .ThenBy(o => o.Status == OfferStatus.Pending ? o.SubmittedAt : DateTime.MinValue)
            .ThenByDescending(o => o.ReviewedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(Row)
            .ToListAsync(cancellationToken);

        var items = rows.Select(r => ToAdmin(r, today)).ToList();
        return new AdminOffersResponse(new PagedResponse<AdminOfferListItem>(items, page, pageSize, total), counts);
    }

    /// <summary>Demandes à valider encore utiles (pastille du back office) : les offres déjà terminées ne comptent pas.</summary>
    public Task<int> CountPendingAsync(CancellationToken cancellationToken)
    {
        var today = Today(PlatformTimeZoneId);
        return db.StoreOffers.CountAsync(o => o.Status == OfferStatus.Pending && o.EndsOn >= today, cancellationToken);
    }

    public async Task<AdminOfferListItem> ApproveAsync(Guid id, Guid adminId, CancellationToken cancellationToken)
    {
        var (offer, today) = await LoadForDecisionAsync(id, cancellationToken);
        if (offer.EndsOn < today)
        {
            throw ApiException.Conflict("Cette offre est déjà terminée : elle ne peut plus être validée.", "offer_expired");
        }

        offer.Status = OfferStatus.Approved;
        offer.RejectionReason = null;
        return await DecideAsync(offer, adminId, cancellationToken);
    }

    public async Task<AdminOfferListItem> RejectAsync(Guid id, Guid adminId, string reason, CancellationToken cancellationToken)
    {
        var (offer, _) = await LoadForDecisionAsync(id, cancellationToken);
        offer.Status = OfferStatus.Rejected;
        offer.RejectionReason = reason.Trim();
        return await DecideAsync(offer, adminId, cancellationToken);
    }

    private async Task<(StoreOffer Offer, DateOnly Today)> LoadForDecisionAsync(Guid id, CancellationToken cancellationToken)
    {
        var offer = await db.StoreOffers.Include(o => o.Store).ThenInclude(s => s.Cities).ThenInclude(c => c.City)
            .SingleOrDefaultAsync(o => o.Id == id, cancellationToken)
            ?? throw ApiException.NotFound("Demande d'offre introuvable (le magasin l'a peut-être retirée).", "offer_not_found");

        // Une seule décision par demande : si le magasin la modifie, elle repasse en attente et peut être revue.
        if (offer.Status != OfferStatus.Pending)
        {
            throw ApiException.Conflict("Cette demande a déjà été traitée.", "offer_already_reviewed");
        }

        return (offer, Today(offer.Store.TimeZoneId()));
    }

    private async Task<AdminOfferListItem> DecideAsync(StoreOffer offer, Guid adminId, CancellationToken cancellationToken)
    {
        offer.ReviewedAt = time.GetUtcNow().UtcDateTime;
        offer.ReviewedById = adminId;
        await db.SaveChangesAsync(cancellationToken);
        logger.OfferDecisionTaken(offer.Id, offer.Store.Name, offer.Status.ToString(), offer.RejectionReason ?? "—");

        var row = await db.StoreOffers.AsNoTracking().Where(o => o.Id == offer.Id).Select(Row).SingleAsync(cancellationToken);
        return ToAdmin(row, Today(PlatformTimeZoneId));
    }

    // ---------- Commun ----------

    private sealed record AdminRow(
        Guid Id, Guid StoreId, string StoreName, string? StoreLogoUrl, string CityName, string Title, string? Details,
        DateOnly EndsOn, OfferStatus Status, string? RejectionReason, DateTime SubmittedAt, DateTime? ReviewedAt);

    private static readonly System.Linq.Expressions.Expression<Func<StoreOffer, AdminRow>> Row = o => new AdminRow(
        o.Id, o.StoreId, o.Store.Name, o.Store.LogoUrl, string.Join(", ", o.Store.Cities.Select(c => c.City.Name).OrderBy(n => n)), o.Title, o.Details,
        o.EndsOn, o.Status, o.RejectionReason, o.SubmittedAt, o.ReviewedAt);

    private static AdminOfferListItem ToAdmin(AdminRow r, DateOnly today) => new(
        r.Id, r.StoreId, r.StoreName, r.StoreLogoUrl, r.CityName, r.Title, r.Details, r.EndsOn, r.Status,
        r.RejectionReason, r.SubmittedAt, r.ReviewedAt, r.EndsOn < today);

    private DateOnly Today(string timeZoneId) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)).DateTime);

    private async Task<(Guid Id, string TimeZoneId)> LoadMyStoreAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var store = await db.Stores.Where(s => s.OwnerId == ownerId)
            .Select(s => new { s.Id, TimeZoneId = s.Cities.OrderBy(c => c.City.Name).Select(c => c.City.TimeZoneId).FirstOrDefault() ?? StoreMapping.DefaultTimeZoneId })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw ApiException.NotFound("Aucun magasin n'est associé à ce compte.", "store_not_found");
        return (store.Id, store.TimeZoneId);
    }

    private static MyStoreOfferResponse ToMine(StoreOffer? offer, DateOnly today) => offer is null
        ? new MyStoreOfferResponse(false, null, null, null, null, null, false, false, today, StoreOfferRules.MaxEndsOn(today))
        : new MyStoreOfferResponse(
            true, offer.Title, offer.Details, offer.EndsOn, offer.Status, offer.RejectionReason,
            IsRunning: offer.Status == OfferStatus.Approved && offer.EndsOn >= today,
            IsExpired: offer.EndsOn < today,
            today, StoreOfferRules.MaxEndsOn(today));
}
