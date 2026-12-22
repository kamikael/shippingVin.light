using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Offers;

namespace api.shippingVin.light.Offers;

/// <summary>
/// Offres de la semaine : le magasin crée, remplace ou retire la sienne ; l'accueil client affiche celles en cours
/// des magasins visibles de la ville. « Aujourd'hui » est toujours la date de la ville du magasin, jamais celle du serveur.
/// </summary>
public sealed class StoreOfferService(AppDbContext db, TimeProvider time)
{
    public async Task<MyStoreOfferResponse> GetMineAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var store = await LoadMyStoreAsync(ownerId, cancellationToken);
        var offer = await db.StoreOffers.AsNoTracking().SingleOrDefaultAsync(o => o.StoreId == store.Id, cancellationToken);
        return ToMine(offer, Today(store.TimeZoneId));
    }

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
                $"Une offre dure au plus {StoreOfferRules.MaxDays} jours : dernier jour possible : le {StoreOfferRules.MaxEndsOn(today):dd/MM/yyyy}.",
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

        await db.SaveChangesAsync(cancellationToken);
        return ToMine(offer, today);
    }

    public async Task<MyStoreOfferResponse> DeleteMineAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var store = await LoadMyStoreAsync(ownerId, cancellationToken);
        await db.StoreOffers.Where(o => o.StoreId == store.Id).ExecuteDeleteAsync(cancellationToken);
        return ToMine(null, Today(store.TimeZoneId));
    }

    /// <summary>
    /// Carrousel de l'accueil : offres en cours des magasins visibles de la ville, celles qui finissent bientôt d'abord.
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
            .Where(o => o.EndsOn >= today && o.Store.CityId == cityId)
            .Where(o => db.Stores.VisibleToPublic().Any(s => s.Id == o.StoreId))
            .OrderBy(o => o.EndsOn).ThenByDescending(o => o.UpdatedAt)
            .Take(StoreOfferRules.MaxOnHome)
            .Select(o => new { o.StoreId, o.Store.Name, o.Store.LogoUrl, o.Title, o.Details, o.EndsOn })
            .ToListAsync(cancellationToken);

        return rows
            .Select(r => new StoreOfferCard(r.StoreId, r.Name, r.LogoUrl, r.Title, r.Details, r.EndsOn, StoreOfferRules.EndsText(r.EndsOn, today)))
            .ToList();
    }

    private DateOnly Today(string timeZoneId) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)).DateTime);

    private async Task<(Guid Id, string TimeZoneId)> LoadMyStoreAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var store = await db.Stores.Where(s => s.OwnerId == ownerId)
            .Select(s => new { s.Id, s.City.TimeZoneId })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw ApiException.NotFound("Aucun magasin n'est associé à ce compte.", "store_not_found");
        return (store.Id, store.TimeZoneId);
    }

    private static MyStoreOfferResponse ToMine(StoreOffer? offer, DateOnly today) => offer is null
        ? new MyStoreOfferResponse(false, null, null, null, false, today, StoreOfferRules.MaxEndsOn(today))
        : new MyStoreOfferResponse(true, offer.Title, offer.Details, offer.EndsOn, offer.EndsOn >= today, today, StoreOfferRules.MaxEndsOn(today));
}
