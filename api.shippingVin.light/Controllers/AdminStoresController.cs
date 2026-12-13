using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Stores;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Controllers;

/// <summary>
/// Back office : examen et cycle de vie des magasins.
/// Pending → Active (valider) ou Rejected (refuser, motif obligatoire) ; Active → Suspended → Active.
/// </summary>
[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
[Tags("Admin · Magasins")]
public sealed class AdminStoresController(AppDbContext db, TimeProvider time) : ControllerBase
{
    private static readonly StoreDocumentType[] RequiredDocuments = Enum.GetValues<StoreDocumentType>();

    [HttpGet(ApiRoutes.Admin.Stores)]
    public async Task<IReadOnlyList<AdminStoreListItem>> GetStores(
        [FromQuery] StoreStatus? status,
        [FromQuery] Guid? cityId,
        CancellationToken cancellationToken)
    {
        var query = db.Stores.AsNoTracking();
        if (status is not null)
        {
            query = query.Where(s => s.Status == status);
        }

        if (cityId is not null)
        {
            query = query.Where(s => s.CityId == cityId);
        }

        return await query
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new AdminStoreListItem(
                s.Id,
                s.Name,
                s.City.Name,
                s.Address,
                s.Status,
                s.Owner.FullName,
                s.PhoneNumber,
                s.Documents.Count,
                s.RejectionReason,
                s.CreatedAt,
                s.ValidatedAt))
            .ToListAsync(cancellationToken);
    }

    [HttpGet(ApiRoutes.Admin.StoreById)]
    [ProducesResponseType<AdminStoreDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<AdminStoreDetailResponse> GetStore(Guid id, CancellationToken cancellationToken) =>
        ToDetail(await LoadAsync(id, cancellationToken));

    /// <summary>Valide un magasin en attente : il devient visible des clients. Les 2 documents sont exigés.</summary>
    [HttpPost(ApiRoutes.Admin.ApproveStore)]
    [ProducesResponseType<AdminStoreDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<AdminStoreDetailResponse> Approve(Guid id, CancellationToken cancellationToken)
    {
        var store = await LoadAsync(id, cancellationToken);
        EnsureStatus(store, StoreStatus.Pending, "valider");

        var missing = RequiredDocuments.Except(store.Documents.Select(d => d.Type)).ToList();
        if (missing.Count > 0)
        {
            throw ApiException.Conflict(
                $"Documents manquants : {string.Join(", ", missing.Select(DocumentLabel))}.", "documents_missing");
        }

        store.Status = StoreStatus.Active;
        store.RejectionReason = null;
        store.ValidatedAt = time.GetUtcNow().UtcDateTime;

        await db.SaveChangesAsync(cancellationToken);
        return ToDetail(store);
    }

    /// <summary>Refuse un magasin en attente. Le motif est enregistré et visible par le magasin.</summary>
    [HttpPost(ApiRoutes.Admin.RejectStore)]
    [ProducesResponseType<AdminStoreDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<AdminStoreDetailResponse> Reject(Guid id, RejectStoreRequest request, CancellationToken cancellationToken)
    {
        var store = await LoadAsync(id, cancellationToken);
        EnsureStatus(store, StoreStatus.Pending, "refuser");

        store.Status = StoreStatus.Rejected;
        store.RejectionReason = request.Reason.Trim();

        await db.SaveChangesAsync(cancellationToken);
        return ToDetail(store);
    }

    /// <summary>Suspend un magasin actif : il disparaît immédiatement du catalogue.</summary>
    [HttpPost(ApiRoutes.Admin.SuspendStore)]
    [ProducesResponseType<AdminStoreDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<AdminStoreDetailResponse> Suspend(Guid id, CancellationToken cancellationToken)
    {
        var store = await LoadAsync(id, cancellationToken);
        EnsureStatus(store, StoreStatus.Active, "suspendre");

        store.Status = StoreStatus.Suspended;
        await db.SaveChangesAsync(cancellationToken);
        return ToDetail(store);
    }

    [HttpPost(ApiRoutes.Admin.ReactivateStore)]
    [ProducesResponseType<AdminStoreDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<AdminStoreDetailResponse> Reactivate(Guid id, CancellationToken cancellationToken)
    {
        var store = await LoadAsync(id, cancellationToken);
        EnsureStatus(store, StoreStatus.Suspended, "réactiver");

        store.Status = StoreStatus.Active;
        await db.SaveChangesAsync(cancellationToken);
        return ToDetail(store);
    }

    private async Task<Store> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        await db.Stores.WithDetails().Include(s => s.Owner).SingleOrDefaultAsync(s => s.Id == id, cancellationToken)
        ?? throw ApiException.NotFound("Magasin introuvable.", "store_not_found");

    private static void EnsureStatus(Store store, StoreStatus expected, string action)
    {
        if (store.Status != expected)
        {
            throw ApiException.Conflict(
                $"Impossible de {action} ce magasin : son statut est « {StatusLabel(store.Status)} ».",
                "invalid_status_transition");
        }
    }

    private AdminStoreDetailResponse ToDetail(Store store) => new(
        store.ToProfile(time.GetUtcNow()),
        store.OwnerId,
        store.Owner.FullName,
        store.Owner.Email,
        store.Owner.PhoneNumber);

    private static string StatusLabel(StoreStatus status) => status switch
    {
        StoreStatus.Pending => "en attente",
        StoreStatus.Active => "actif",
        StoreStatus.Rejected => "refusé",
        StoreStatus.Suspended => "suspendu",
        _ => status.ToString()
    };

    private static string DocumentLabel(StoreDocumentType type) => type switch
    {
        StoreDocumentType.TradeRegister => "registre du commerce",
        StoreDocumentType.AlcoholLicense => "licence de vente d'alcool",
        _ => type.ToString()
    };
}
