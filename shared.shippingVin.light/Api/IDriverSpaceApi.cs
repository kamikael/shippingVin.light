using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Contracts.Drivers;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit de l'espace livreur (app mobile, rôle Livreur).</summary>
public interface IDriverSpaceApi
{
    /// <summary>« Devenir livreur » : crée le compte (connecté directement), en attente de validation.</summary>
    [Post("/" + ApiRoutes.DriverSpace.Register)]
    Task<AuthResponse> RegisterAsync([Body] RegisterDriverRequest request, CancellationToken cancellationToken = default);

    [Get("/" + ApiRoutes.DriverSpace.Me)]
    [Headers("Authorization: Bearer")]
    Task<DriverProfileResponse> GetMeAsync(CancellationToken cancellationToken = default);

    /// <summary>Dépose (ou remplace) un document : envoyer d'abord le fichier via IFilesApi (catégorie DriverDocument).</summary>
    [Post("/" + ApiRoutes.DriverSpace.Documents)]
    [Headers("Authorization: Bearer")]
    Task<DriverProfileResponse> SubmitDocumentAsync([Body] SubmitDriverDocumentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Photo du livreur : envoyer d'abord l'image via IFilesApi (catégorie Profile).</summary>
    [Put("/" + ApiRoutes.DriverSpace.Photo)]
    [Headers("Authorization: Bearer")]
    Task<DriverProfileResponse> SetPhotoAsync([Body] SetDriverPhotoRequest request, CancellationToken cancellationToken = default);

    /// <summary>Interrupteur « disponible » : seulement un livreur validé (sinon 409 « driver_not_active »).</summary>
    [Put("/" + ApiRoutes.DriverSpace.Availability)]
    [Headers("Authorization: Bearer")]
    Task<DriverSummaryResponse> SetAvailabilityAsync([Body] SetDriverAvailabilityRequest request, CancellationToken cancellationToken = default);

    /// <summary>Tuiles « Livrées aujourd'hui » et « Espèces à reverser ».</summary>
    [Get("/" + ApiRoutes.DriverSpace.Summary)]
    [Headers("Authorization: Bearer")]
    Task<DriverSummaryResponse> GetSummaryAsync(CancellationToken cancellationToken = default);

    /// <summary>Missions proposées (livreur validé et disponible, sa ville), en cours et terminées aujourd'hui.</summary>
    [Get("/" + ApiRoutes.DriverSpace.Missions)]
    [Headers("Authorization: Bearer")]
    Task<DriverMissionsResponse> GetMissionsAsync(CancellationToken cancellationToken = default);

    /// <summary>Détail : magasin, client (téléphone et position après acceptation), lignes, à encaisser ou payée.</summary>
    [Get("/" + ApiRoutes.DriverSpace.MissionById)]
    [Headers("Authorization: Bearer")]
    Task<MissionDetailResponse> GetMissionAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>Premier arrivé gagne : sinon 409 « mission_taken » (la mission disparaît chez les autres).</summary>
    [Post("/" + ApiRoutes.DriverSpace.AcceptMission)]
    [Headers("Authorization: Bearer")]
    Task<MissionDetailResponse> AcceptMissionAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>« J'ai récupéré la commande » : en cours de livraison (409 « not_ready_for_pickup » avant le paiement).</summary>
    [Post("/" + ApiRoutes.DriverSpace.PickUp)]
    [Headers("Authorization: Bearer")]
    Task<MissionDetailResponse> PickUpAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>« Confirmer la remise » : 400 sans contrôle d'âge ; paiement à la livraison : montant reçu = à encaisser.</summary>
    [Post("/" + ApiRoutes.DriverSpace.Deliver)]
    [Headers("Authorization: Bearer")]
    Task<MissionDetailResponse> DeliverAsync(string reference, [Body] DeliverMissionRequest request, CancellationToken cancellationToken = default);

    /// <summary>« Signaler un échec de livraison » : commande échouée, colis rapporté au magasin.</summary>
    [Post("/" + ApiRoutes.DriverSpace.Fail)]
    [Headers("Authorization: Bearer")]
    Task<MissionDetailResponse> FailAsync(string reference, [Body] FailMissionRequest request, CancellationToken cancellationToken = default);

    /// <summary>« Je ne peux plus faire cette mission » : avant la récupération seulement (409 après), reproposée aux autres.</summary>
    [Post("/" + ApiRoutes.DriverSpace.AbandonMission)]
    [Headers("Authorization: Bearer")]
    Task<MissionDetailResponse> AbandonMissionAsync(string reference, [Body] AbandonMissionRequest request, CancellationToken cancellationToken = default);
}
