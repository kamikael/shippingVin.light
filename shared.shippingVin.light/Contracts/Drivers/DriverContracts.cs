using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Drivers;

/// <summary>Documents exigés selon le véhicule : la CNI toujours ; permis et carte grise pour une moto ou une voiture.</summary>
public static class DriverDocuments
{
    public static IReadOnlyList<DriverDocumentType> RequiredFor(VehicleType vehicle) => vehicle == VehicleType.Bicycle
        ? [DriverDocumentType.IdCard]
        : [DriverDocumentType.IdCard, DriverDocumentType.DrivingLicense, DriverDocumentType.VehicleRegistration];

    public static string Label(DriverDocumentType type) => type switch
    {
        DriverDocumentType.IdCard => "Carte nationale d'identité",
        DriverDocumentType.DrivingLicense => "Permis de conduire",
        _ => "Carte grise du véhicule",
    };
}

/// <summary>« Devenir livreur », étape 1 : crée le compte (rôle Livreur) en attente de validation.</summary>
/// <param name="CityId">Ville où il livre : il ne reçoit que les missions des magasins de cette ville.</param>
/// <param name="AcceptTerms">« Je certifie que ces informations sont exactes et je m'engage à vérifier l'âge de chaque client. »</param>
public sealed record RegisterDriverRequest(
    string FullName,
    string PhoneNumber,
    string Email,
    DateOnly DateOfBirth,
    string Password,
    Guid CityId,
    VehicleType Vehicle,
    bool AcceptTerms);

/// <summary>Étape 2 : un document (fichier déjà envoyé, catégorie DriverDocument, privé). Remplace le précédent du même type.</summary>
public sealed record SubmitDriverDocumentRequest(DriverDocumentType Type, string FileUrl);

/// <summary>Étape 2 : « Votre photo (visage bien visible) » (fichier envoyé, catégorie Profile).</summary>
public sealed record SetDriverPhotoRequest(string PhotoUrl);

/// <summary>Interrupteur de l'écran « Missions disponibles ».</summary>
public sealed record SetDriverAvailabilityRequest(bool IsAvailable);

/// <summary>Document envoyé, vu par le livreur : type et date seulement (le fichier n'est visible que par l'admin).</summary>
public sealed record DriverDocumentResponse(DriverDocumentType Type, DateTime SubmittedAt);

/// <summary>Profil du livreur connecté (écran « En attente de validation », profil).</summary>
/// <param name="MissingDocuments">Documents encore à envoyer pour son véhicule.</param>
public sealed record DriverProfileResponse(
    Guid Id,
    string FullName,
    string? PhoneNumber,
    Guid CityId,
    string CityName,
    VehicleType Vehicle,
    string? PhotoUrl,
    DriverStatus Status,
    string? RejectionReason,
    bool IsAvailable,
    bool IsOnMission,
    IReadOnlyList<DriverDocumentResponse> Documents,
    IReadOnlyList<DriverDocumentType> MissingDocuments,
    DateTime CreatedAt,
    DateTime? ValidatedAt);

/// <summary>Tuiles de l'écran « Missions disponibles ».</summary>
/// <param name="DeliveredToday">Livrées aujourd'hui (heure de sa ville).</param>
/// <param name="CashToRemit">Espèces encaissées à reverser (FCFA).</param>
public sealed record DriverSummaryResponse(int DeliveredToday, decimal CashToRemit, bool IsAvailable);

/// <summary>
/// Temps réel (<c>HubEvents.DriverChanged</c>, admins) : un livreur s'est inscrit, a changé de disponibilité ou de statut
/// (page A3 mise à jour sans recharger).
/// </summary>
public sealed record DriverChangedEvent(Guid DriverId, DriverStatus Status, bool IsAvailable, bool IsOnMission);

// ---------- Back office (A3) ----------

/// <summary>Ligne du tableau A3.</summary>
public sealed record AdminDriverListItem(
    Guid Id,
    string FullName,
    string? PhoneNumber,
    string CityName,
    VehicleType Vehicle,
    string? PhotoUrl,
    DriverStatus Status,
    bool IsAvailable,
    bool IsOnMission,
    decimal CashToRemit,
    int DeliveriesCount,
    DateTime CreatedAt,
    DateTime? ValidatedAt);

/// <summary>Compteurs des puces : Tous, À valider, Disponibles, En livraison, Suspendus.</summary>
public sealed record AdminDriverCounts(int All, int Pending, int Available, int OnMission, int Suspended);

public sealed record AdminDriversResponse(PagedResponse<AdminDriverListItem> Page, AdminDriverCounts Counts);

/// <summary>Document vu par l'admin : le fichier privé (IFilesApi.GetPrivateAsync).</summary>
public sealed record AdminDriverDocumentResponse(DriverDocumentType Type, string FileUrl, DateTime SubmittedAt);

/// <param name="Remittances">Dernières remises d'espèces notées (la plus récente d'abord).</param>
public sealed record AdminDriverDetailResponse(
    AdminDriverListItem Driver,
    string? Email,
    DateOnly? DateOfBirth,
    string? RejectionReason,
    IReadOnlyList<AdminDriverDocumentResponse> Documents,
    IReadOnlyList<DriverDocumentType> MissingDocuments,
    IReadOnlyList<CashRemittanceResponse>? Remittances = null);

/// <summary>« Noter une remise d'espèces » : argent rendu par le livreur à l'admin (FCFA, au plus ses espèces à reverser).</summary>
public sealed record RecordCashRemittanceRequest(decimal Amount);

/// <summary>Une remise d'espèces : montant, date, admin qui l'a reçue.</summary>
public sealed record CashRemittanceResponse(Guid Id, decimal Amount, DateTime ReceivedAt, string ReceivedByName);

/// <param name="Reason">Motif montré au livreur (ex. « Permis illisible »).</param>
public sealed record RejectDriverRequest(string Reason);
