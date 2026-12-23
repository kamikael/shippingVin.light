using System.Globalization;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Products;
using api.shippingVin.light.RateLimiting;
using api.shippingVin.light.Offers;
using api.shippingVin.light.Stores;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Contracts.Products;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Controllers;

/// <summary>
/// Catalogue client, consultable sans compte (débit limité). Seuls les magasins actifs d'une ville active et leurs
/// produits actifs y apparaissent. Lectures en projection directe vers les DTO (Select), sans suivi des entités.
/// </summary>
[ApiController]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Catalog)]
[Produces("application/json")]
[Tags("Catalogue")]
public sealed class CatalogController(AppDbContext db, TimeProvider time, StoreOfferService offers) : ControllerBase
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 50;

    private static readonly StringComparer NameOrder =
        StringComparer.Create(CultureInfo.GetCultureInfo("fr-FR"), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);

    /// <summary>
    /// Magasins actifs d'une ville (écran 05) : ouverts d'abord, puis par nom.
    /// <paramref name="group"/> : seulement les magasins ayant au moins un produit actif de ce groupe.
    /// </summary>
    /// <remarks>
    /// L'état d'ouverture dépend des horaires et du fuseau de la ville : il se calcule en C#, donc le tri et la
    /// pagination se font après lecture des magasins de la ville (quelques dizaines, en une seule requête).
    /// </remarks>
    [HttpGet(ApiRoutes.Catalog.Stores)]
    [ProducesResponseType<PagedResponse<StoreSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<PagedResponse<StoreSummaryResponse>> GetStores(
        [FromQuery] Guid? cityId,
        [FromQuery] CategoryGroup? group,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        if (cityId is null)
        {
            throw ApiException.BadRequest("Choisissez une ville.", "city_required");
        }

        (page, pageSize) = ClampPaging(page, pageSize);

        var query = db.Stores.AsNoTracking().VisibleToPublic().SellingIn(cityId.Value);
        if (group is not null)
        {
            query = query.Where(s => db.Products.Any(p => p.StoreId == s.Id && p.IsActive && p.Category.Group == group));
        }

        var rows = await query.SelectCards(db.Products).ToListAsync(cancellationToken);

        var now = time.GetUtcNow();
        var stores = rows
            .Select(r => r.ToSummary(now))
            .OrderBy(s => !s.OpenStatus.IsOpenNow)
            .ThenBy(s => s.Name, NameOrder)
            .ToList();

        var items = stores.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new PagedResponse<StoreSummaryResponse>(items, page, pageSize, stores.Count);
    }

    /// <summary>
    /// Recherche de l'accueil (« Un vin, une bière, un magasin ») : magasins dont le nom correspond (ouverts d'abord)
    /// et produits correspondants des magasins de la ville (en stock d'abord). Insensible à la casse et aux accents ;
    /// moins de 2 caractères : résultats vides.
    /// </summary>
    [HttpGet(ApiRoutes.Catalog.Search)]
    [ProducesResponseType<CatalogSearchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<CatalogSearchResponse> Search([FromQuery] Guid? cityId, [FromQuery] string? q, CancellationToken cancellationToken)
    {
        if (cityId is null)
        {
            throw ApiException.BadRequest("Choisissez une ville.", "city_required");
        }

        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < CatalogSearch.MinLength)
        {
            return new CatalogSearchResponse([], []);
        }

        var storeRows = await db.Stores.AsNoTracking().VisibleToPublic()
            .SellingIn(cityId.Value)
            .SearchByName(q, db.Database)
            .OrderBy(s => s.Name)
            .Take(CatalogSearch.MaxStores * 3) // tri final (ouverts d'abord) après calcul des horaires
            .SelectCards(db.Products)
            .ToListAsync(cancellationToken);

        var now = time.GetUtcNow();
        var stores = storeRows
            .Select(r => r.ToSummary(now))
            .OrderBy(s => !s.OpenStatus.IsOpenNow)
            .ThenBy(s => s.Name, NameOrder)
            .Take(CatalogSearch.MaxStores)
            .ToList();

        var products = await db.Products.AsNoTracking().VisibleToPublic()
            .Where(p => p.Store.Cities.Any(c => c.CityId == cityId))
            .SearchByName(q, db.Database)
            .OrderBy(p => p.Stock == 0).ThenBy(p => p.Name).ThenBy(p => p.Store.Name).ThenBy(p => p.Id)
            .Take(CatalogSearch.MaxProducts)
            .Select(p => new ProductSearchResult(
                p.Id,
                p.StoreId,
                p.Store.Name,
                p.Name,
                p.Category.Group,
                p.Price,
                p.PromoPrice,
                p.VolumeCl,
                p.Photos.OrderBy(ph => ph.SortOrder).Select(ph => ph.Url).FirstOrDefault(),
                p.Stock == 0))
            .ToListAsync(cancellationToken);

        return new CatalogSearchResponse(stores, products);
    }

    /// <summary>
    /// Offres de la semaine en cours des magasins visibles de la ville (carrousel de l'accueil), celles qui finissent
    /// bientôt d'abord. Liste vide : l'app masque le carrousel.
    /// </summary>
    [HttpGet(ApiRoutes.Catalog.Offers)]
    [ProducesResponseType<IReadOnlyList<StoreOfferCard>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<IReadOnlyList<StoreOfferCard>> GetOffers([FromQuery] Guid? cityId, CancellationToken cancellationToken) =>
        cityId is null
            ? throw ApiException.BadRequest("Choisissez une ville.", "city_required")
            : offers.ListForCityAsync(cityId.Value, cancellationToken);

    /// <summary>En-tête du magasin (écran 06).</summary>
    [HttpGet(ApiRoutes.Catalog.StoreById)]
    [ProducesResponseType<StoreSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreSummaryResponse> GetStore(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Stores.AsNoTracking().VisibleToPublic()
            .Where(s => s.Id == id)
            .SelectCards(db.Products)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw StoreNotFound();

        return row.ToSummary(time.GetUtcNow());
    }

    /// <summary>
    /// Produits actifs d'un magasin (écran 06). Les produits épuisés restent listés, marqués IsOutOfStock, après ceux
    /// en stock. La photo affichée est la 1re de l'ordre choisi par le magasin.
    /// <paramref name="search"/> : insensible à la casse et aux accents. <paramref name="promo"/> = true : section « Promotions ».
    /// </summary>
    [HttpGet(ApiRoutes.Catalog.StoreProducts)]
    [ProducesResponseType<PagedResponse<ProductSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<PagedResponse<ProductSummaryResponse>> GetStoreProducts(
        Guid id,
        [FromQuery] CategoryGroup? group,
        [FromQuery] Guid? categoryId,
        [FromQuery] string? search,
        [FromQuery] bool? promo,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        if (!await db.Stores.VisibleToPublic().AnyAsync(s => s.Id == id, cancellationToken))
        {
            throw StoreNotFound();
        }

        (page, pageSize) = ClampPaging(page, pageSize);

        var query = db.Products.AsNoTracking().Where(p => p.StoreId == id && p.IsActive).SearchByName(search, db.Database);
        if (group is not null)
        {
            query = query.Where(p => p.Category.Group == group);
        }

        if (categoryId is not null)
        {
            query = query.Where(p => p.CategoryId == categoryId);
        }

        if (promo == true)
        {
            query = query.Where(p => p.PromoPrice != null);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(p => p.Stock == 0).ThenBy(p => p.Category.DisplayOrder).ThenBy(p => p.Name).ThenBy(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new ProductSummaryResponse(
                p.Id,
                p.StoreId,
                p.Name,
                p.CategoryId,
                p.Category.Name,
                p.Category.Group,
                p.Price,
                p.PromoPrice,
                p.VolumeCl,
                p.Vintage,
                p.Country,
                p.Photos.OrderBy(ph => ph.SortOrder).Select(ph => ph.Url).FirstOrDefault(),
                p.Stock == 0))
            .ToListAsync(cancellationToken);

        return new PagedResponse<ProductSummaryResponse>(items, page, pageSize, total);
    }

    /// <summary>
    /// Fiche produit avec toutes ses photos, dans l'ordre du magasin (carrousel de l'écran 07).
    /// Un produit épuisé, ou d'un magasin fermé, reste consultable avec IsOrderable = false.
    /// </summary>
    [HttpGet(ApiRoutes.Catalog.ProductById)]
    [ProducesResponseType<ProductDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ProductDetailResponse> GetProduct(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Products.AsNoTracking()
            .VisibleToPublic()
            .Where(p => p.Id == id)
            .Select(p => new
            {
                p.Id,
                p.StoreId,
                StoreName = p.Store.Name,
                p.Name,
                p.CategoryId,
                CategoryName = p.Category.Name,
                CategoryGroup = p.Category.Group,
                p.Description,
                p.Price,
                p.PromoPrice,
                p.VolumeCl,
                p.AlcoholDegree,
                p.Vintage,
                p.Country,
                p.Region,
                p.Brand,
                p.Grapes,
                p.Stock,
                PhotoUrls = p.Photos.OrderBy(ph => ph.SortOrder).Select(ph => ph.Url).ToList(),
                p.Store.IsAcceptingOrders,
                TimeZoneId = p.Store.Cities.OrderBy(c => c.City.Name).Select(c => c.City.TimeZoneId).FirstOrDefault() ?? StoreMapping.DefaultTimeZoneId,
                OpeningHours = p.Store.OpeningHours
                    .Select(h => new OpeningHoursDto(h.DayOfWeek, h.Opens, h.Closes, h.IsClosed))
                    .ToList(),
            })
            .AsSplitQuery()
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw ApiException.NotFound("Produit introuvable.", "product_not_found");

        var isStoreOpen = StoreMapping
            .OpenStatus(row.OpeningHours, row.IsAcceptingOrders, row.TimeZoneId, time.GetUtcNow())
            .IsOpenNow;
        var isOutOfStock = row.Stock == 0;

        return new ProductDetailResponse(
            row.Id,
            row.StoreId,
            row.StoreName,
            row.Name,
            row.CategoryId,
            row.CategoryName,
            row.CategoryGroup,
            row.Description,
            row.Price,
            row.PromoPrice,
            row.VolumeCl,
            row.AlcoholDegree,
            row.Vintage,
            row.Country,
            row.Region,
            row.Brand,
            row.Grapes,
            row.Stock,
            isOutOfStock,
            isStoreOpen,
            !isOutOfStock && isStoreOpen,
            row.PhotoUrls);
    }

    private static (int Page, int PageSize) ClampPaging(int page, int pageSize) =>
        (Math.Max(page, 1), Math.Clamp(pageSize, 1, MaxPageSize));

    private static ApiException StoreNotFound() => ApiException.NotFound("Magasin introuvable.", "store_not_found");
}
