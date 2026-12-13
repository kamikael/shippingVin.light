using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Products;
using api.shippingVin.light.Stores;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Products;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Controllers;

/// <summary>Catalogue public : magasins actifs et leurs produits actifs. Un magasin en attente, refusé ou suspendu (ou d'une ville inactive) n'y apparaît jamais.</summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
[Tags("Catalogue")]
public sealed class CatalogController(AppDbContext db, TimeProvider time) : ControllerBase
{
    private const int MaxPageSize = 50;

    /// <summary>Magasins actifs (d'une ville si précisée), avec leur état d'ouverture (écran 05).</summary>
    [HttpGet(ApiRoutes.Stores.Base)]
    public async Task<IReadOnlyList<StoreSummaryResponse>> GetStores([FromQuery] Guid? cityId, CancellationToken cancellationToken)
    {
        var query = db.Stores.AsNoTracking().VisibleToPublic();
        if (cityId is not null)
        {
            query = query.Where(s => s.CityId == cityId);
        }

        var stores = await query
            .Include(s => s.City)
            .Include(s => s.OpeningHours)
            .OrderBy(s => s.Name)
            .ToListAsync(cancellationToken);

        var now = time.GetUtcNow();
        return stores.Select(s => s.ToSummary(now)).ToList();
    }

    [HttpGet(ApiRoutes.Stores.ById)]
    [ProducesResponseType<StoreSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreSummaryResponse> GetStore(Guid id, CancellationToken cancellationToken)
    {
        var store = await db.Stores.AsNoTracking().VisibleToPublic()
            .Include(s => s.City)
            .Include(s => s.OpeningHours)
            .SingleOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw ApiException.NotFound("Magasin introuvable.", "store_not_found");

        return store.ToSummary(time.GetUtcNow());
    }

    /// <summary>
    /// Produits actifs d'un magasin visible (écran 06). Les produits épuisés restent listés, marqués IsOutOfStock,
    /// après ceux en stock. La photo affichée est la 1re de l'ordre choisi par le magasin.
    /// </summary>
    [HttpGet(ApiRoutes.Stores.Products)]
    [ProducesResponseType<PagedResponse<ProductSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<PagedResponse<ProductSummaryResponse>> GetStoreProducts(
        Guid id,
        [FromQuery] CategoryGroup? group,
        [FromQuery] Guid? categoryId,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (!await db.Stores.VisibleToPublic().AnyAsync(s => s.Id == id, cancellationToken))
        {
            throw ApiException.NotFound("Magasin introuvable.", "store_not_found");
        }

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = db.Products.AsNoTracking().Where(p => p.StoreId == id && p.IsActive);
        if (group is not null)
        {
            query = query.Where(p => p.Category.Group == group);
        }

        if (categoryId is not null)
        {
            query = query.Where(p => p.CategoryId == categoryId);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = ProductQueries.ContainsPattern(search);
            query = query.Where(p => EF.Functions.ILike(p.Name, pattern, @"\"));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(p => p.Stock == 0).ThenBy(p => p.Category.DisplayOrder).ThenBy(p => p.Name)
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

    /// <summary>Fiche produit (écran 07). Un produit épuisé reste consultable, avec IsOrderable = false.</summary>
    [HttpGet(ApiRoutes.Products.ById)]
    [ProducesResponseType<ProductDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ProductDetailResponse> GetProduct(Guid id, CancellationToken cancellationToken)
    {
        var product = await db.Products.AsNoTracking()
            .VisibleToPublic(db.Stores)
            .Include(p => p.Store)
            .Include(p => p.Category)
            .Include(p => p.Photos)
            .SingleOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw ApiException.NotFound("Produit introuvable.", "product_not_found");

        return product.ToDetail();
    }
}
