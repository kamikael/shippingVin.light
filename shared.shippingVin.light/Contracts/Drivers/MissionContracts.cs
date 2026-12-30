using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Drivers;

/// <summary>Où en est une mission pour le livreur connecté.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<MissionState>))]
public enum MissionState
{
    /// <summary>Proposée : commande acceptée par un magasin de sa ville, sans livreur.</summary>
    Offered = 1,

    /// <summary>Acceptée par lui, pas encore remise.</summary>
    Current = 2,

    /// <summary>Terminée aujourd'hui (livrée, échouée, abandonnée).</summary>
    Done = 3,
}

/// <summary>Carte d'une mission (écran « Missions disponibles », « En cours », historique du jour).</summary>
/// <param name="StoreArea">Adresse du magasin (« Akwa, rue Joss »).</param>
/// <param name="IsReady">Le magasin a marqué la commande prête.</param>
/// <param name="DeliveryArea">Où livrer, en texte (précisions du client) ; null s'il ne l'a pas encore indiqué.</param>
/// <param name="CashToCollect">« À encaisser 25 500 F » (paiement à la livraison) ; 0 si payée par Mobile Money.</param>
/// <param name="IsPaid">Payée par Mobile Money.</param>
/// <param name="DriverEarning">Gain du livreur pour cette course (FCFA).</param>
/// <param name="ReadyBy">
/// « prête à 18 h 15 » : heure où le magasin l'a marquée prête, sinon estimée (début de la préparation, ou accord du magasin
/// pour une mission proposée, + durée de préparation du magasin).
/// </param>
public sealed record MissionSummaryResponse(
    string Reference,
    MissionState State,
    OrderStatus OrderStatus,
    DeliveryStatus? DeliveryStatus,
    string StoreName,
    string StoreArea,
    bool IsReady,
    string? DeliveryArea,
    int ItemCount,
    decimal CashToCollect,
    bool IsPaid,
    PaymentMethod PaymentMethod,
    decimal DriverEarning,
    DateTime? AcceptedAt,
    DateTime? ReadyBy);

/// <summary>Missions du livreur connecté : proposées (si validé et disponible), en cours, terminées aujourd'hui.</summary>
public sealed record DriverMissionsResponse(
    IReadOnlyList<MissionSummaryResponse> Offered,
    IReadOnlyList<MissionSummaryResponse> Current,
    IReadOnlyList<MissionSummaryResponse> DoneToday);

/// <summary>« 1 × Domaine des Collines 2019 · 75 cl ».</summary>
public sealed record MissionLineResponse(string ProductName, int Quantity, int? VolumeCl);

/// <summary>
/// Détail d'une mission : magasin (nom, adresse, téléphone, position), client et lignes. Avant d'accepter, le
/// livreur ne voit ni le téléphone ni la position exacte du client (seulement la zone écrite).
/// </summary>
/// <param name="ClientName">« Aïcha N. » (prénom et initiale du nom), après acceptation seulement.</param>
public sealed record MissionDetailResponse(
    MissionSummaryResponse Mission,
    string StoreAddress,
    string StorePhone,
    double StoreLatitude,
    double StoreLongitude,
    string? ClientName,
    string? ClientPhone,
    double? DeliveryLatitude,
    double? DeliveryLongitude,
    string? DeliveryLandmark,
    IReadOnlyList<MissionLineResponse> Lines);
