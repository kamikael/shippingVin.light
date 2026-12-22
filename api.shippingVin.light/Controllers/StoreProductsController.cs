using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Observability;
using api.shippingVin.light.Storage;
using api.shippingVin.light.Products;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Products;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Storage;

namespace api.shippingVin.light.Controllers;

/// <summary>
/// Catalogue du magasin connecté. Chaque action ne voit que les produits de ce magasin :
/// l'id d'un produit d'un autre magasin renvoie 404, comme un produit inexistant.
/// </summary>
[ApiController]
[Authorize(Roles = AppRoles.Store)]
[Produces("application/json")]
[Tags("Espace magasin · Produits")]
public sealed class StoreProductsController(
    AppDbContext db,
    IFileStorage storage,
    FileUrls fileUrls,
    ILogger<StoreProductsController> logger) : ControllerBase
{
    private const int MaxPageSize = 50;

    [HttpGet(ApiRoutes.StoreSpace.Products)]
    public async Task<PagedResponse<StoreProductListItem>> GetProducts(
        [FromQuery] string? search,
        [FromQuery] Guid? categoryId,
        [FromQuery] CategoryGroup? group,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var storeId = await GetMyStoreIdAsync(cancellationToken);
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = db.Products.AsNoTracking().Where(p => p.StoreId == storeId);
        query = query.SearchByName(search, db.Database);

        if (categoryId is not null)
        {
            query = query.Where(p => p.CategoryId == categoryId);
        }

        if (group is not null)
        {
            query = query.Where(p => p.Category.Group == group);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(p => p.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new StoreProductListItem(
                p.Id,
                p.Name,
                p.Category.Name,
                p.Price,
                p.PromoPrice,
                p.Stock,
                p.IsActive,
                p.Stock == 0,
                p.Photos.OrderBy(ph => ph.SortOrder).Select(ph => ph.Url).FirstOrDefault(),
                p.Photos.Count,
                p.VolumeCl))
            .ToListAsync(cancellationToken);

        return new PagedResponse<StoreProductListItem>(items, page, pageSize, total);
    }

    [HttpGet(ApiRoutes.StoreSpace.ProductById)]
    [ProducesResponseType<StoreProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreProductResponse> GetProduct(Guid id, CancellationToken cancellationToken) =>
        (await LoadMyProductAsync(id, cancellationToken)).ToStoreResponse();

    [HttpPost(ApiRoutes.StoreSpace.Products)]
    [ProducesResponseType<StoreProductResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<StoreProductResponse>> CreateProduct(CreateProductRequest request, CancellationToken cancellationToken)
    {
        var product = new Product { StoreId = await GetMyStoreIdAsync(cancellationToken) };
        Apply(product, request);
        product.Photos = (request.PhotoUrls ?? [])
            .Select((url, i) => new ProductPhoto { ProductId = product.Id, Url = fileUrls.ToStored(url), SortOrder = i })
            .ToList();

        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);
        logger.ProductCreated(product.Id, product.StoreId);

        var created = await LoadMyProductAsync(product.Id, cancellationToken);
        return CreatedAtAction(nameof(GetProduct), new { id = product.Id }, created.ToStoreResponse());
    }

    [HttpPut(ApiRoutes.StoreSpace.ProductById)]
    [ProducesResponseType<StoreProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreProductResponse> UpdateProduct(Guid id, UpdateProductRequest request, CancellationToken cancellationToken)
    {
        var product = await LoadMyProductAsync(id, cancellationToken);
        EnsureCanBeActive(request.IsActive, product.Photos.Count);

        Apply(product, request);
        await db.SaveChangesAsync(cancellationToken);
        return await ReloadAsync(product, cancellationToken);
    }

    /// <summary>
    /// Supprime le produit et ses photos. S'il a déjà été commandé (référencé par une commande),
    /// la base refuse la suppression : le produit est alors désactivé (masqué) à la place.
    /// </summary>
    [HttpDelete(ApiRoutes.StoreSpace.ProductById)]
    [ProducesResponseType<DeleteProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<DeleteProductResponse> DeleteProduct(Guid id, CancellationToken cancellationToken)
    {
        var product = await LoadMyProductAsync(id, cancellationToken);
        var photoUrls = product.Photos.Select(ph => ph.Url).ToList();

        db.Products.Remove(product);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.IsForeignKeyViolation())
        {
            db.ChangeTracker.Clear();
            await db.Products
                .Where(p => p.Id == id)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.IsActive, false)
                    .SetProperty(p => p.UpdatedAt, DateTime.UtcNow), cancellationToken);
            return new DeleteProductResponse(Deleted: false);
        }

        await DeleteFilesAsync(photoUrls);
        return new DeleteProductResponse(Deleted: true);
    }

    /// <summary>Ajuste le stock (+/-). Opération atomique : le stock ne descend jamais sous 0, même avec des ventes simultanées.</summary>
    [HttpPatch(ApiRoutes.StoreSpace.ProductStock)]
    [ProducesResponseType<StoreProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<StoreProductResponse> AdjustStock(Guid id, AdjustStockRequest request, CancellationToken cancellationToken)
    {
        var product = await LoadMyProductAsync(id, cancellationToken);

        var updated = await db.Products
            .Where(p => p.Id == id && p.Stock + request.Delta >= 0)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Stock, p => p.Stock + request.Delta)
                .SetProperty(p => p.UpdatedAt, DateTime.UtcNow), cancellationToken);

        if (updated == 0)
        {
            throw ApiException.Conflict(
                $"Stock insuffisant : il reste {product.Stock} unité(s), impossible d'en retirer {-request.Delta}.",
                "stock_negative");
        }

        return await ReloadAsync(product, cancellationToken);
    }

    /// <summary>Masque ou réaffiche le produit sans le supprimer. L'activer exige au moins une photo.</summary>
    [HttpPatch(ApiRoutes.StoreSpace.ProductActive)]
    [ProducesResponseType<StoreProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreProductResponse> SetActive(Guid id, SetProductActiveRequest request, CancellationToken cancellationToken)
    {
        var product = await LoadMyProductAsync(id, cancellationToken);
        EnsureCanBeActive(request.IsActive, product.Photos.Count);

        product.IsActive = request.IsActive;
        await db.SaveChangesAsync(cancellationToken);
        return product.ToStoreResponse();
    }

    /// <summary>Ajoute une photo en dernière position. 6 photos maximum par produit.</summary>
    [HttpPost(ApiRoutes.StoreSpace.ProductPhotos)]
    [ProducesResponseType<StoreProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<StoreProductResponse> AddPhoto(Guid id, AddProductPhotoRequest request, CancellationToken cancellationToken)
    {
        var product = await LoadMyProductAsync(id, cancellationToken);

        if (product.Photos.Count >= Product.MaxPhotos)
        {
            throw ApiException.Conflict(
                $"Ce produit a déjà {Product.MaxPhotos} photos, le maximum. Supprimez-en une avant d'en ajouter.",
                "too_many_photos");
        }

        var url = fileUrls.ToStored(request.Url);
        if (product.Photos.Any(ph => ph.Url == url))
        {
            throw ApiException.Conflict("Cette photo est déjà sur le produit.", "duplicate_photo");
        }

        product.Photos.Add(new ProductPhoto
        {
            ProductId = product.Id,
            Url = url,
            SortOrder = product.Photos.Count == 0 ? 0 : product.Photos.Max(ph => ph.SortOrder) + 1
        });

        await db.SaveChangesAsync(cancellationToken);
        return product.ToStoreResponse();
    }

    /// <summary>Supprime une photo. La dernière photo d'un produit actif ne peut pas être supprimée : le masquer d'abord.</summary>
    [HttpDelete(ApiRoutes.StoreSpace.ProductPhotoById)]
    [ProducesResponseType<StoreProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<StoreProductResponse> DeletePhoto(Guid id, Guid photoId, CancellationToken cancellationToken)
    {
        var product = await LoadMyProductAsync(id, cancellationToken);
        var photo = product.Photos.SingleOrDefault(ph => ph.Id == photoId)
            ?? throw ApiException.NotFound("Photo introuvable.", "photo_not_found");

        if (product.IsActive && product.Photos.Count == 1)
        {
            throw ApiException.Conflict(
                "Un produit visible doit garder au moins une photo. Masquez-le avant de supprimer sa dernière photo.",
                "last_photo");
        }

        product.Photos.Remove(photo);
        db.ProductPhotos.Remove(photo);
        product.Photos.OrderBy(ph => ph.SortOrder).Renumber();

        await db.SaveChangesAsync(cancellationToken);
        await DeleteFilesAsync([photo.Url]);
        return product.ToStoreResponse();
    }

    /// <summary>Change l'ordre des photos : la 1re de la liste devient la photo principale vue par les clients.</summary>
    [HttpPut(ApiRoutes.StoreSpace.ProductPhotosOrder)]
    [ProducesResponseType<StoreProductResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreProductResponse> ReorderPhotos(Guid id, ReorderProductPhotosRequest request, CancellationToken cancellationToken)
    {
        var product = await LoadMyProductAsync(id, cancellationToken);

        var current = product.Photos.Select(ph => ph.Id).ToHashSet();
        if (!current.SetEquals(request.PhotoIds) || request.PhotoIds.Count != current.Count)
        {
            throw new ValidationException([new ValidationFailure(
                nameof(ReorderProductPhotosRequest.PhotoIds),
                "La liste doit contenir toutes les photos du produit, chacune une seule fois.")]);
        }

        request.PhotoIds.Select(photoId => product.Photos.Single(ph => ph.Id == photoId)).Renumber();

        await db.SaveChangesAsync(cancellationToken);
        return product.ToStoreResponse();
    }

    // ---------- Aides ----------

    private async Task<Guid> GetMyStoreIdAsync(CancellationToken cancellationToken)
    {
        var ownerId = User.GetUserId();
        var storeId = await db.Stores.Where(s => s.OwnerId == ownerId).Select(s => (Guid?)s.Id)
            .SingleOrDefaultAsync(cancellationToken);
        return storeId ?? throw ApiException.NotFound("Aucun magasin n'est associé à ce compte.", "store_not_found");
    }

    /// <summary>Le produit, seulement s'il appartient au magasin connecté ; sinon 404.</summary>
    private async Task<Product> LoadMyProductAsync(Guid id, CancellationToken cancellationToken)
    {
        var ownerId = User.GetUserId();
        return await db.Products
            .Include(p => p.Category)
            .Include(p => p.Photos)
            .SingleOrDefaultAsync(p => p.Id == id && p.Store.OwnerId == ownerId, cancellationToken)
            ?? throw ApiException.NotFound("Produit introuvable.", "product_not_found");
    }

    private async Task<StoreProductResponse> ReloadAsync(Product product, CancellationToken cancellationToken)
    {
        await db.Entry(product).ReloadAsync(cancellationToken);
        await db.Entry(product).Reference(p => p.Category).LoadAsync(cancellationToken);
        return product.ToStoreResponse();
    }

    private static void Apply(Product product, IProductFields fields)
    {
        product.Name = fields.Name.Trim();
        product.CategoryId = fields.CategoryId;
        product.Description = string.IsNullOrWhiteSpace(fields.Description) ? null : fields.Description.Trim();
        product.Price = fields.Price;
        product.PromoPrice = fields.PromoPrice;
        product.VolumeCl = fields.VolumeCl;
        product.AlcoholDegree = fields.AlcoholDegree;
        product.Vintage = fields.Vintage;
        product.Country = Clean(fields.Country);
        product.Region = Clean(fields.Region);
        product.Brand = Clean(fields.Brand);
        product.Grapes = Clean(fields.Grapes);
        product.Stock = fields.Stock;
        product.IsActive = fields.IsActive;
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static void EnsureCanBeActive(bool isActive, int photoCount)
    {
        if (isActive && photoCount == 0)
        {
            throw new ValidationException([new ValidationFailure(
                nameof(IProductFields.IsActive), "Ajoutez au moins une photo avant d'activer le produit.")]);
        }
    }

    private async Task DeleteFilesAsync(IEnumerable<string> urls)
    {
        foreach (var url in urls)
        {
            try
            {
                await storage.DeleteAsync(url);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Suppression impossible du fichier {Url}", url);
            }
        }
    }
}
