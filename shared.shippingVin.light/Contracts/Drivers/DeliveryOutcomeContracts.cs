using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Drivers;

/// <summary>
/// « Confirmer la remise » (écran Remise, étape 3 sur 3). Aucune bouteille sans contrôle d'âge : <paramref name="IdVerified"/>
/// doit être vrai (sinon 400). Paiement à la livraison : espèces encaissées et montant reçu = montant à encaisser.
/// </summary>
/// <param name="IdVerified">« J'ai vérifié la pièce : le client est majeur. »</param>
/// <param name="IdDocument">Pièce présentée (CNI, passeport, permis).</param>
/// <param name="CashCollected">Espèces encaissées (paiement à la livraison seulement).</param>
/// <param name="AmountReceived">Montant reçu en FCFA (paiement à la livraison seulement).</param>
public sealed record DeliverMissionRequest(bool IdVerified, IdDocumentType? IdDocument, bool CashCollected = false, decimal? AmountReceived = null);

/// <summary>« Signaler un échec de livraison » : commande échouée, colis rapporté au magasin.</summary>
public sealed record FailMissionRequest(DeliveryFailureReason Reason);

/// <summary>
/// « Je ne peux plus faire cette mission » : seulement avant « J'ai récupéré la commande ». La mission est reproposée aux
/// autres livreurs de la ville ; la commande garde son état (payée, en préparation, prête).
/// </summary>
public sealed record AbandonMissionRequest(MissionAbandonReason Reason);

/// <summary>Libellés des motifs d'échec et des pièces (app livreur, client, admin).</summary>
public static class DeliveryOutcomeLabels
{
    public static string Of(DeliveryFailureReason reason) => reason switch
    {
        DeliveryFailureReason.AgeNotProven => "Âge non prouvé",
        DeliveryFailureReason.CustomerMinor => "Client mineur",
        DeliveryFailureReason.CustomerAbsent => "Client absent",
        DeliveryFailureReason.CustomerUnreachable => "Client injoignable",
        DeliveryFailureReason.AddressNotFound => "Adresse introuvable",
        _ => "Échec de livraison",
    };

    public static string Of(MissionAbandonReason reason) => reason switch
    {
        MissionAbandonReason.VehicleBreakdown => "Panne du véhicule",
        MissionAbandonReason.Accident => "Accident",
        _ => "Autre empêchement",
    };

    public static string Of(IdDocumentType document) => document switch
    {
        IdDocumentType.NationalIdCard => "Carte nationale d'identité",
        IdDocumentType.Passport => "Passeport",
        IdDocumentType.DrivingLicence => "Permis de conduire",
        _ => "Pièce d'identité",
    };

    /// <summary>Échec pour âge : signalement sur le client, et remboursement si Mobile Money déjà payé.</summary>
    public static bool IsAgeRelated(DeliveryFailureReason reason) =>
        reason is DeliveryFailureReason.AgeNotProven or DeliveryFailureReason.CustomerMinor;
}
