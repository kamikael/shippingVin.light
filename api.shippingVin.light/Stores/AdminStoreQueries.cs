using api.shippingVin.light.Data;
using api.shippingVin.light.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Stores;

/// <summary>Requêtes du tableau des magasins du back office (écran A2).</summary>
public static class AdminStoreQueries
{
    public const int MaxPageSize = 100;

    public static IQueryable<Store> SearchByName(this IQueryable<Store> stores, string? term, DatabaseFacade database)
    {
        // Mêmes règles que la recherche de produits : chaque mot doit figurer, tirets et apostrophes = espaces.
        foreach (var pattern in ProductQueries.WordPatterns(term))
        {
            stores = database.IsNpgsql()
                ? stores.Where(s => EF.Functions.ILike(SearchFunctions.Unaccent(s.Name), pattern, @"\"))
                : stores.Where(s => EF.Functions.Like(SearchFunctions.Unaccent(s.Name), pattern, @"\"));
        }

        return stores;
    }

    public static async Task<AdminStoresResponse> ListAsync(
        AppDbContext db,
        StoreStatus? status,
        Guid? cityId,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var scope = db.Stores.AsNoTracking().SearchByName(search, db.Database);
        if (cityId is not null)
        {
            scope = scope.Where(s => s.CityId == cityId);
        }

        // Compteurs des filtres : ville et recherche appliquées, statut non.
        var byStatus = await scope
            .GroupBy(s => s.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Status, g => g.Count, cancellationToken);
        var counts = new AdminStoreCounts(
            byStatus.Values.Sum(),
            byStatus.GetValueOrDefault(StoreStatus.Pending),
            byStatus.GetValueOrDefault(StoreStatus.Active),
            byStatus.GetValueOrDefault(StoreStatus.Suspended));

        var filtered = status is null ? scope : scope.Where(s => s.Status == status);
        var total = status is null ? counts.All : byStatus.GetValueOrDefault(status.Value);

        var items = await filtered
            // Les demandes à examiner d'abord, puis les plus récentes.
            .OrderBy(s => s.Status == StoreStatus.Pending ? 0 : 1)
            .ThenByDescending(s => s.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new AdminStoreListItem(
                s.Id,
                s.Name,
                s.City.Name,
                s.Address,
                s.Status,
                s.Owner.FullName,
                s.PhoneNumber,
                s.LogoUrl,
                s.Documents.Count,
                db.Products.Count(p => p.StoreId == s.Id),
                null, // Commandes : ajoutées avec l'Epic Commandes.
                s.RejectionReason,
                s.CreatedAt,
                s.ValidatedAt,
                s.UpdatedAt))
            .ToListAsync(cancellationToken);

        return new AdminStoresResponse(new PagedResponse<AdminStoreListItem>(items, page, pageSize, total), counts);
    }
}
