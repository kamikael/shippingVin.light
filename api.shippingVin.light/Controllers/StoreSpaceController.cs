using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Storage;
using api.shippingVin.light.Stores;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Storage;

namespace api.shippingVin.light.Controllers;

/// <summary>Espace magasin : inscription et gestion du magasin du compte connecté.</summary>
[ApiController]
[Authorize(Roles = AppRoles.Store)]
[Produces("application/json")]
[Tags("Espace magasin")]
public sealed class StoreSpaceController(
    AppDbContext db,
    AccountService accounts,
    TokenService tokens,
    IFileStorage storage,
    FileUrls fileUrls,
    TimeProvider time,
    OrderService orders,
    ILogger<StoreSpaceController> logger) : ControllerBase
{
    /// <summary>Inscription : crée le compte du responsable (rôle Store) et le magasin en attente de validation.</summary>
    [HttpPost(ApiRoutes.StoreSpace.Register)]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterStoreRequest request, CancellationToken cancellationToken)
    {
        var phone = accounts.NormalizePhone(request.PhoneNumber);

        var user = await accounts.CreateAsync(
            new NewAccount(request.OwnerFullName, request.Email, request.PhoneNumber, request.Password),
            AppRoles.Store,
            user =>
            {
                db.Stores.Add(new Store
                {
                    OwnerId = user.Id,
                    Name = request.StoreName.Trim(),
                    PhoneNumber = phone,
                    Address = request.Address.Trim(),
                    CityId = request.CityId,
                    Latitude = request.Latitude,
                    Longitude = request.Longitude,
                    Status = StoreStatus.Pending,
                    OpeningHours = StoreMapping.DefaultOpeningHours()
                });
                return Task.CompletedTask;
            },
            cancellationToken);

        var response = await tokens.IssueAsync(user, cancellationToken);
        return CreatedAtAction(nameof(GetMyStore), null, response);
    }

    /// <summary>Profil du magasin, avec son statut et le motif d'un éventuel refus.</summary>
    [HttpGet(ApiRoutes.StoreSpace.Me)]
    [ProducesResponseType<StoreProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreProfileResponse> GetMyStore(CancellationToken cancellationToken)
    {
        var store = await LoadMyStoreAsync(cancellationToken);
        return store.ToProfile(time.GetUtcNow());
    }

    /// <summary>Met à jour le profil (nom, téléphone, adresse, ville, position, logo, façade).</summary>
    [HttpPut(ApiRoutes.StoreSpace.Me)]
    [ProducesResponseType<StoreProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreProfileResponse> UpdateMyStore(UpdateStoreProfileRequest request, CancellationToken cancellationToken)
    {
        var store = await LoadMyStoreAsync(cancellationToken);
        var logoUrl = request.LogoUrl is null ? null : fileUrls.ToStored(request.LogoUrl);
        var facadePhotoUrl = request.FacadePhotoUrl is null ? null : fileUrls.ToStored(request.FacadePhotoUrl);

        // Comparaison sur la forme enregistrée : la même image renvoyée en URL absolue n'est pas « remplacée ».
        var replacedFiles = new[] { (store.LogoUrl, logoUrl), (store.FacadePhotoUrl, facadePhotoUrl) }
            .Where(f => f.Item1 is not null && f.Item1 != f.Item2)
            .Select(f => f.Item1!)
            .ToList();

        store.Name = request.Name.Trim();
        store.PhoneNumber = accounts.NormalizePhone(request.PhoneNumber);
        store.Address = request.Address.Trim();
        store.CityId = request.CityId;
        store.Latitude = request.Latitude;
        store.Longitude = request.Longitude;
        store.LogoUrl = logoUrl;
        store.FacadePhotoUrl = facadePhotoUrl;
        ResubmitIfRejected(store);

        await db.SaveChangesAsync(cancellationToken);
        await DeleteFilesAsync(replacedFiles);

        return await ReloadProfileAsync(store.Id, cancellationToken);
    }

    /// <summary>Horaires des 7 jours (ouverture, fermeture, case « fermé »).</summary>
    [HttpPut(ApiRoutes.StoreSpace.OpeningHours)]
    [ProducesResponseType<StoreProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreProfileResponse> UpdateOpeningHours(UpdateOpeningHoursRequest request, CancellationToken cancellationToken)
    {
        var store = await LoadMyStoreAsync(cancellationToken);

        foreach (var day in request.Days)
        {
            var hours = store.OpeningHours.SingleOrDefault(h => h.DayOfWeek == day.DayOfWeek);
            if (hours is null)
            {
                hours = new StoreOpeningHours { StoreId = store.Id, DayOfWeek = day.DayOfWeek };
                store.OpeningHours.Add(hours);
            }

            hours.Opens = day.Opens;
            hours.Closes = day.Closes;
            hours.IsClosed = day.IsClosed;
        }

        await db.SaveChangesAsync(cancellationToken);
        return store.ToProfile(time.GetUtcNow());
    }

    /// <summary>« Fermer temporairement » (pause des commandes) ou rouvrir.</summary>
    [HttpPut(ApiRoutes.StoreSpace.AcceptingOrders)]
    [ProducesResponseType<StoreProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreProfileResponse> SetAcceptingOrders(SetAcceptingOrdersRequest request, CancellationToken cancellationToken)
    {
        var store = await LoadMyStoreAsync(cancellationToken);
        store.IsAcceptingOrders = request.IsAcceptingOrders;

        await db.SaveChangesAsync(cancellationToken);
        return store.ToProfile(time.GetUtcNow());
    }

    /// <summary>
    /// Dépose ou remplace un document (registre du commerce, licence d'alcool).
    /// Le fichier est d'abord envoyé via POST /api/v1/files?category=StoreDocument (dossier privé).
    /// </summary>
    [HttpPost(ApiRoutes.StoreSpace.Documents)]
    [ProducesResponseType<StoreProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreProfileResponse> SubmitDocument(SubmitStoreDocumentRequest request, CancellationToken cancellationToken)
    {
        var store = await LoadMyStoreAsync(cancellationToken);
        string? replacedFile = null;

        var fileUrl = fileUrls.ToStored(request.FileUrl);
        var document = store.Documents.SingleOrDefault(d => d.Type == request.Type);
        if (document is null)
        {
            store.Documents.Add(new StoreDocument { StoreId = store.Id, Type = request.Type, FileUrl = fileUrl });
        }
        else if (document.FileUrl != fileUrl)
        {
            replacedFile = document.FileUrl;
            document.FileUrl = fileUrl;
        }

        ResubmitIfRejected(store);
        await db.SaveChangesAsync(cancellationToken);

        if (replacedFile is not null)
        {
            await DeleteFilesAsync([replacedFile]);
        }

        return store.ToProfile(time.GetUtcNow());
    }

    /// <summary>Accueil du magasin : tuiles du jour (ville du magasin) et commandes « À accepter maintenant ».</summary>
    [HttpGet(ApiRoutes.StoreSpace.Dashboard)]
    [ProducesResponseType<StoreDashboardResponse>(StatusCodes.Status200OK)]
    public async Task<StoreDashboardResponse> GetDashboard(CancellationToken cancellationToken) =>
        await StoreOrderQueries.DashboardAsync(db, await MyStoreIdAsync(cancellationToken), time.GetUtcNow(), cancellationToken);

    /// <summary>Un onglet de « Commandes » : Nouvelles (la plus ancienne d'abord), En cours, Terminées (50 dernières).</summary>
    [HttpGet(ApiRoutes.StoreSpace.Orders)]
    [ProducesResponseType<StoreOrderListResponse>(StatusCodes.Status200OK)]
    public async Task<StoreOrderListResponse> GetOrders([FromQuery] StoreOrderTab tab, CancellationToken cancellationToken) =>
        await StoreOrderQueries.ListAsync(db, await MyStoreIdAsync(cancellationToken), tab == 0 ? StoreOrderTab.New : tab, cancellationToken);

    /// <summary>Détail d'une commande du magasin : client (prénom et initiale), articles avec le stock actuel, actions possibles.</summary>
    [HttpGet(ApiRoutes.StoreSpace.OrderById)]
    [ProducesResponseType<StoreOrderDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<StoreOrderDetailResponse> GetOrder(string reference, CancellationToken cancellationToken) =>
        await StoreOrderQueries.DetailAsync(db, await MyStoreIdAsync(cancellationToken), reference, cancellationToken);

    /// <summary>
    /// « Marquer comme prête » : seulement « À préparer » (Mobile Money : donc payée), sinon 409. Le livreur est prévenu.
    /// </summary>
    [HttpPost(ApiRoutes.StoreSpace.OrderReady)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> MarkReady(string reference, CancellationToken cancellationToken)
    {
        await orders.MarkReadyAsync(reference, await MyStoreIdAsync(cancellationToken), cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Accepte une commande reçue : elle passe « en recherche de livreur » et est proposée aux livreurs de la ville.
    /// Le client ne paie qu'après l'accord d'un livreur.
    /// </summary>
    [HttpPost(ApiRoutes.StoreSpace.AcceptOrder)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AcceptOrder(string reference, CancellationToken cancellationToken)
    {
        await orders.AcceptByStoreAsync(reference, await MyStoreIdAsync(cancellationToken), cancellationToken);
        return NoContent();
    }

    /// <summary>Refuse une commande (rupture, magasin fermé, autre) : le stock revient et le client est prévenu.</summary>
    [HttpPost(ApiRoutes.StoreSpace.RejectOrder)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RejectOrder(string reference, RejectOrderRequest request, CancellationToken cancellationToken)
    {
        await orders.RejectByStoreAsync(reference, await MyStoreIdAsync(cancellationToken), request.Reason, request.Details, cancellationToken);
        return NoContent();
    }

    private async Task<Guid> MyStoreIdAsync(CancellationToken cancellationToken)
    {
        var ownerId = User.GetUserId();
        return await db.Stores.Where(s => s.OwnerId == ownerId).Select(s => (Guid?)s.Id).SingleOrDefaultAsync(cancellationToken)
            ?? throw ApiException.NotFound("Aucun magasin n'est associé à ce compte.", "store_not_found");
    }

    private async Task<Store> LoadMyStoreAsync(CancellationToken cancellationToken)
    {
        var ownerId = User.GetUserId();
        return await db.Stores.WithDetails().SingleOrDefaultAsync(s => s.OwnerId == ownerId, cancellationToken)
            ?? throw ApiException.NotFound("Aucun magasin n'est associé à ce compte.", "store_not_found");
    }

    private async Task<StoreProfileResponse> ReloadProfileAsync(Guid storeId, CancellationToken cancellationToken)
    {
        // Recharge la ville si elle a changé.
        var store = await db.Stores.AsNoTracking().WithDetails().SingleAsync(s => s.Id == storeId, cancellationToken);
        return store.ToProfile(time.GetUtcNow());
    }

    /// <summary>Un magasin refusé qui corrige son dossier repasse en attente de validation.</summary>
    private static void ResubmitIfRejected(Store store)
    {
        if (store.Status == StoreStatus.Rejected)
        {
            store.Status = StoreStatus.Pending;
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
                // Le fichier orphelin n'empêche pas la mise à jour.
                logger.LogWarning(ex, "Suppression impossible de l'ancien fichier {Url}", url);
            }
        }
    }
}
