using api.shippingVin.light.Auth;
using api.shippingVin.light.Drivers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Contracts.Drivers;

namespace api.shippingVin.light.Controllers;

/// <summary>Espace livreur : inscription, documents, photo, interrupteur « disponible », tuiles de l'écran Missions.</summary>
[ApiController]
[Authorize(Roles = AppRoles.Driver)]
[Produces("application/json")]
[Tags("Espace livreur")]
public sealed class DriverSpaceController(DriverService drivers, MissionService missions, TokenService tokens) : ControllerBase
{
    /// <summary>« Devenir livreur », étape 1 : crée le compte (rôle Livreur) en attente de validation ; connecté directement.</summary>
    [HttpPost(ApiRoutes.DriverSpace.Register)]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterDriverRequest request, CancellationToken cancellationToken)
    {
        var user = await drivers.RegisterAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetMe), null, await tokens.IssueAsync(user, cancellationToken));
    }

    /// <summary>Profil : statut de validation, motif d'un refus, documents envoyés (sans les fichiers) et manquants.</summary>
    [HttpGet(ApiRoutes.DriverSpace.Me)]
    public Task<DriverProfileResponse> GetMe(CancellationToken cancellationToken) =>
        drivers.ProfileAsync(User.GetUserId(), cancellationToken);

    /// <summary>Étape 2 : CNI, permis, carte grise (fichier privé, catégorie DriverDocument). Remplace le précédent.</summary>
    [HttpPost(ApiRoutes.DriverSpace.Documents)]
    public Task<DriverProfileResponse> SubmitDocument(SubmitDriverDocumentRequest request, CancellationToken cancellationToken) =>
        drivers.SubmitDocumentAsync(User.GetUserId(), request, cancellationToken);

    /// <summary>Étape 2 : « Votre photo (visage bien visible) » (catégorie Profile).</summary>
    [HttpPut(ApiRoutes.DriverSpace.Photo)]
    public Task<DriverProfileResponse> SetPhoto(SetDriverPhotoRequest request, CancellationToken cancellationToken) =>
        drivers.SetPhotoAsync(User.GetUserId(), request.PhotoUrl, cancellationToken);

    /// <summary>Interrupteur de l'écran Missions : seuls les livreurs validés et disponibles reçoivent des missions.</summary>
    [HttpPut(ApiRoutes.DriverSpace.Availability)]
    [ProducesResponseType<DriverSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<DriverSummaryResponse> SetAvailability(SetDriverAvailabilityRequest request, CancellationToken cancellationToken) =>
        drivers.SetAvailabilityAsync(User.GetUserId(), request.IsAvailable, cancellationToken);

    /// <summary>Tuiles « Livrées aujourd'hui » et « Espèces à reverser ».</summary>
    [HttpGet(ApiRoutes.DriverSpace.Summary)]
    public Task<DriverSummaryResponse> GetSummary(CancellationToken cancellationToken) =>
        drivers.SummaryAsync(User.GetUserId(), cancellationToken);

    /// <summary>Missions proposées (validé et disponible, sa ville seulement), en cours, terminées aujourd'hui.</summary>
    [HttpGet(ApiRoutes.DriverSpace.Missions)]
    public Task<DriverMissionsResponse> GetMissions(CancellationToken cancellationToken) =>
        missions.ListAsync(User.GetUserId(), cancellationToken);

    /// <summary>Détail : magasin, client (téléphone et position après acceptation), lignes, à encaisser ou payée.</summary>
    [HttpGet(ApiRoutes.DriverSpace.MissionById)]
    [ProducesResponseType<MissionDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<MissionDetailResponse> GetMission(string reference, CancellationToken cancellationToken) =>
        missions.DetailAsync(User.GetUserId(), reference, cancellationToken);

    /// <summary>Accepter la mission : premier arrivé gagne (409 « mission_taken » pour les autres).</summary>
    [HttpPost(ApiRoutes.DriverSpace.AcceptMission)]
    [ProducesResponseType<MissionDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<MissionDetailResponse> AcceptMission(string reference, CancellationToken cancellationToken) =>
        missions.AcceptAsync(User.GetUserId(), reference, cancellationToken);

    /// <summary>« J'ai récupéré la commande » : en cours de livraison ; client et magasin prévenus.</summary>
    [HttpPost(ApiRoutes.DriverSpace.PickUp)]
    [ProducesResponseType<MissionDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<MissionDetailResponse> PickUp(string reference, CancellationToken cancellationToken) =>
        missions.PickUpAsync(User.GetUserId(), reference, cancellationToken);

    /// <summary>
    /// « Confirmer la remise » : pièce vérifiée obligatoire (400 sinon). Paiement à la livraison : espèces encaissées et
    /// montant reçu = montant à encaisser. Livrée, compteur du livreur +1, espèces ajoutées à « à reverser ».
    /// </summary>
    [HttpPost(ApiRoutes.DriverSpace.Deliver)]
    [ProducesResponseType<MissionDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<MissionDetailResponse> Deliver(string reference, DeliverMissionRequest request, CancellationToken cancellationToken) =>
        missions.DeliverAsync(User.GetUserId(), reference, request, cancellationToken);

    /// <summary>
    /// « Signaler un échec de livraison » : commande échouée, colis rapporté au magasin. Âge non prouvé ou client mineur :
    /// signalement sur le client et, si Mobile Money déjà payé, paiement « à rembourser ».
    /// </summary>
    [HttpPost(ApiRoutes.DriverSpace.Fail)]
    [ProducesResponseType<MissionDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<MissionDetailResponse> Fail(string reference, FailMissionRequest request, CancellationToken cancellationToken) =>
        missions.FailAsync(User.GetUserId(), reference, request.Reason, cancellationToken);

    /// <summary>
    /// « Je ne peux plus faire cette mission » : seulement avant « J'ai récupéré la commande » (409 ensuite). La mission est
    /// reproposée aux autres livreurs de la ville, la commande garde son état et le client est prévenu.
    /// </summary>
    [HttpPost(ApiRoutes.DriverSpace.AbandonMission)]
    [ProducesResponseType<MissionDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<MissionDetailResponse> Abandon(string reference, AbandonMissionRequest request, CancellationToken cancellationToken) =>
        missions.AbandonAsync(User.GetUserId(), reference, request.Reason, cancellationToken);
}
