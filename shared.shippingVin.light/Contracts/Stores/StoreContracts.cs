using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Stores;

// ---------- Espace magasin ----------

/// <summary>Inscription d'un magasin : crée le compte du responsable (rôle Store) et le magasin en attente de validation.</summary>
/// <param name="PhoneNumber">Téléphone du responsable (connexion) et du magasin. Cameroun : +237 et 9 chiffres.</param>
/// <param name="CityIds">Villes où le magasin vend (au moins une, au plus <see cref="StoreCityRules.MaxCities"/>).</param>
public sealed record RegisterStoreRequest(
    string OwnerFullName,
    string Email,
    string PhoneNumber,
    string Password,
    string StoreName,
    string Address,
    IReadOnlyList<Guid> CityIds,
    double Latitude,
    double Longitude,
    bool AcceptTerms);

/// <param name="LogoUrl">URL renvoyée par l'envoi de fichier (catégorie Store), ou null.</param>
/// <param name="FacadePhotoUrl">URL renvoyée par l'envoi de fichier (catégorie Store), ou null.</param>
public sealed record UpdateStoreProfileRequest(
    string Name,
    string PhoneNumber,
    string Address,
    IReadOnlyList<Guid> CityIds,
    double Latitude,
    double Longitude,
    string? LogoUrl,
    string? FacadePhotoUrl);

/// <param name="DayOfWeek">0 = dimanche … 6 = samedi.</param>
/// <param name="Opens">Heure d'ouverture locale (« 09:00:00 »).</param>
/// <param name="Closes">Heure de fermeture locale. Plus tôt que l'ouverture = fermeture après minuit (ex. 18:00 → 02:00).</param>
/// <param name="IsClosed">Case « fermé » : le magasin n'ouvre pas ce jour-là.</param>
public sealed record OpeningHoursDto(DayOfWeek DayOfWeek, TimeOnly Opens, TimeOnly Closes, bool IsClosed);

/// <param name="Days">Les 7 jours de la semaine, chacun une seule fois.</param>
public sealed record UpdateOpeningHoursRequest(IReadOnlyList<OpeningHoursDto> Days);

/// <param name="IsAcceptingOrders">false : bouton « Fermer temporairement » (pause des commandes).</param>
public sealed record SetAcceptingOrdersRequest(bool IsAcceptingOrders);

/// <param name="FileUrl">URL privée renvoyée par l'envoi de fichier (catégorie StoreDocument).</param>
public sealed record SubmitStoreDocumentRequest(StoreDocumentType Type, string FileUrl);

public sealed record StoreDocumentResponse(Guid Id, StoreDocumentType Type, string FileUrl, DateTime UploadedAt);

/// <summary>État d'ouverture calculé à partir des horaires, dans le fuseau de la ville (écran 05 : « Ouvert · ferme à 22 h »).</summary>
/// <param name="IsOpenNow">Ouvert selon les horaires et pas en pause.</param>
/// <param name="ClosesAt">Heure de fermeture du créneau en cours (si ouvert).</param>
/// <param name="NextOpeningAt">Prochaine ouverture dans les 7 jours (si fermé et pas en pause).</param>
/// <param name="IsAcceptingOrders">false : fermé temporairement par le magasin.</param>
public sealed record StoreOpenStatus(bool IsOpenNow, DateTimeOffset? ClosesAt, DateTimeOffset? NextOpeningAt, bool IsAcceptingOrders);

/// <summary>Profil complet du magasin, vu par son responsable (et par l'admin).</summary>
/// <param name="RejectionReason">Motif du dernier refus, visible par le magasin.</param>
public sealed record StoreProfileResponse(
    Guid Id,
    string Name,
    string PhoneNumber,
    string Address,
    IReadOnlyList<StoreCityResponse> Cities,
    double Latitude,
    double Longitude,
    string? LogoUrl,
    string? FacadePhotoUrl,
    StoreStatus Status,
    string? RejectionReason,
    bool IsAcceptingOrders,
    DateTime CreatedAt,
    DateTime? ValidatedAt,
    IReadOnlyList<OpeningHoursDto> OpeningHours,
    IReadOnlyList<StoreDocumentResponse> Documents,
    StoreOpenStatus OpenStatus)
{
    /// <summary>« Douala, Yaoundé » (affichage).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string CityNames => string.Join(", ", Cities.Select(c => c.Name));
}

/// <summary>Ville où le magasin vend.</summary>
public sealed record StoreCityResponse(Guid Id, string Name);

public static class StoreCityRules
{
    public const int MaxCities = 10;
}

// ---------- Catalogue public ----------

/// <summary>Magasin tel que le voit un client (uniquement les magasins actifs) : carte de l'écran 05 et en-tête de l'écran 06.</summary>
/// <param name="OpenStatus">
/// IsOpenNow = false : le magasin ne prend pas de commande. Afficher « Fermé · ouvre à 10 h » avec NextOpeningAt
/// (heure locale de la ville), ou « Fermé » seul si NextOpeningAt est null (fermeture temporaire).
/// </param>
/// <param name="ProductsCount">Nombre de produits actifs (épuisés compris).</param>
public sealed record StoreSummaryResponse(
    Guid Id,
    string Name,
    string Address,
    IReadOnlyList<Guid> CityIds,
    double Latitude,
    double Longitude,
    string? LogoUrl,
    string? FacadePhotoUrl,
    StoreOpenStatus OpenStatus,
    int ProductsCount);

// ---------- Back office ----------

/// <summary>Ligne du tableau A2.</summary>
/// <param name="CityNames">Villes où le magasin vend : « Douala, Yaoundé ».</param>
/// <param name="ProductsCount">Tous les produits du magasin (actifs ou non).</param>
/// <param name="OrdersLast30Days">Commandes des 30 derniers jours ; null tant que les commandes n'existent pas (affiché « — »).</param>
/// <param name="UpdatedAt">Dernière modification (sert de date de suspension : « Suspendu le … »).</param>
public sealed record AdminStoreListItem(
    Guid Id,
    string Name,
    string CityNames,
    string Address,
    StoreStatus Status,
    string OwnerFullName,
    string PhoneNumber,
    string? LogoUrl,
    int DocumentsCount,
    int ProductsCount,
    int? OrdersLast30Days,
    string? RejectionReason,
    DateTime CreatedAt,
    DateTime? ValidatedAt,
    DateTime UpdatedAt);

/// <summary>Compteurs des filtres « Tous / À valider / Actifs / Suspendus » (selon la ville et la recherche, sans le filtre de statut).</summary>
/// <param name="All">Tous les magasins, refusés compris.</param>
public sealed record AdminStoreCounts(int All, int Pending, int Active, int Suspended);

public sealed record AdminStoresResponse(PagedResponse<AdminStoreListItem> Page, AdminStoreCounts Counts);

/// <summary>Motifs de refus proposés à l'admin (le texte choisi est envoyé tel quel et montré au magasin).</summary>
public static class StoreRejectionReasons
{
    public const string UnreadableDocument = "Document illisible";
    public const string MissingLicense = "Licence de vente d'alcool manquante";
    public const string IncompleteInformation = "Informations incomplètes";

    public static readonly IReadOnlyList<string> Predefined = [UnreadableDocument, MissingLicense, IncompleteInformation];
}

/// <summary>Détail pour l'examen d'une demande (responsable, adresse, documents).</summary>
public sealed record AdminStoreDetailResponse(
    StoreProfileResponse Store,
    Guid OwnerId,
    string OwnerFullName,
    string? OwnerEmail,
    string? OwnerPhoneNumber);

/// <param name="Reason">Motif obligatoire, montré au magasin (ex. « Licence d'alcool manquante »).</param>
public sealed record RejectStoreRequest(string Reason);
