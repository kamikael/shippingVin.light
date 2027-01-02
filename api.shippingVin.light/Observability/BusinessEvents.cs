namespace api.shippingVin.light.Observability;

/// <summary>
/// Événements métier journalisés. Chacun a un EventId stable (Id + Name) : dans le fichier JSON,
/// filtrer sur EventId.Name (ex. « CommandeCreee ») pour suivre un type d'événement.
/// Les messages ne contiennent que des identifiants et des montants : jamais de mot de passe, jeton ni
/// numéro de paiement en clair (masqués de toute façon par <see cref="SensitiveDataMasker"/>).
/// </summary>
public static partial class BusinessEvents
{
    // ---------- Magasins et produits (1xxx) ----------

    [LoggerMessage(EventId = 1001, EventName = "DecisionMagasin", Level = LogLevel.Information,
        Message = "Événement métier : magasin {MagasinId} ({MagasinNom}) → {Decision}. Motif : {Motif}")]
    public static partial void StoreDecisionTaken(this ILogger logger, Guid magasinId, string magasinNom, string decision, string motif);

    [LoggerMessage(EventId = 1101, EventName = "ProduitCree", Level = LogLevel.Information,
        Message = "Événement métier : produit {ProduitId} créé par le magasin {MagasinId}")]
    public static partial void ProductCreated(this ILogger logger, Guid produitId, Guid magasinId);

    // ---------- Commandes (2xxx) : à appeler par le module Commandes (S3) ----------

    [LoggerMessage(EventId = 2001, EventName = "CommandeCreee", Level = LogLevel.Information,
        Message = "Événement métier : commande {CommandeId} créée par le client {ClientId} chez le magasin {MagasinId}, total {MontantFcfa} FCFA")]
    public static partial void OrderCreated(this ILogger logger, string commandeId, Guid clientId, Guid magasinId, decimal montantFcfa);

    [LoggerMessage(EventId = 2002, EventName = "CommandeAcceptee", Level = LogLevel.Information,
        Message = "Événement métier : commande {CommandeId} acceptée par le magasin {MagasinId}")]
    public static partial void OrderAccepted(this ILogger logger, string commandeId, Guid magasinId);

    [LoggerMessage(EventId = 2003, EventName = "CommandeRefusee", Level = LogLevel.Information,
        Message = "Événement métier : commande {CommandeId} refusée par le magasin {MagasinId}. Motif : {Motif}")]
    public static partial void OrderRefused(this ILogger logger, string commandeId, Guid magasinId, string motif);

    [LoggerMessage(EventId = 2004, EventName = "CommandeAccepteeLivreur", Level = LogLevel.Information,
        Message = "Événement métier : commande {CommandeId} acceptée par un livreur → {Statut}")]
    public static partial void OrderAcceptedByDriver(this ILogger logger, string commandeId, string statut);

    [LoggerMessage(EventId = 2005, EventName = "CommandeExpiree", Level = LogLevel.Information,
        Message = "Événement métier : commande {CommandeId} {Statut} automatiquement. Motif : {Motif}")]
    public static partial void OrderExpired(this ILogger logger, string commandeId, string statut, string motif);

    [LoggerMessage(EventId = 2006, EventName = "MoyenPaiementChange", Level = LogLevel.Information,
        Message = "Événement métier : commande {CommandeId} : paiement {Avant} → {Apres}")]
    public static partial void OrderPaymentMethodChanged(this ILogger logger, string commandeId, string avant, string apres);

    /// <summary>Preuve du contrôle d'âge en cas de contrôle : qui a remis, quand (horodatage du journal) et quelle pièce.</summary>
    [LoggerMessage(EventId = 2007, EventName = "RemiseConfirmee", Level = LogLevel.Information,
        Message = "Événement métier : commande {CommandeId} remise par le livreur {LivreurId}, âge vérifié sur {Piece} à {RemiseLe:o}")]
    public static partial void DeliveryConfirmed(this ILogger logger, string commandeId, Guid livreurId, string piece, DateTime remiseLe);

    [LoggerMessage(EventId = 2008, EventName = "LivraisonEchouee", Level = LogLevel.Information,
        Message = "Événement métier : commande {CommandeId} non livrée par le livreur {LivreurId} à {EchecLe:o}. Motif : {Motif}. Signalement : {Signalement}, remboursement : {Remboursement}")]
    public static partial void DeliveryFailed(this ILogger logger, string commandeId, Guid livreurId, DateTime echecLe, string motif, bool signalement, bool remboursement);

    [LoggerMessage(EventId = 2009, EventName = "MissionAbandonnee", Level = LogLevel.Information,
        Message = "Événement métier : mission {CommandeId} abandonnée avant la récupération par le livreur {LivreurId}. Motif : {Motif}. Reproposée aux livreurs de la ville")]
    public static partial void MissionAbandoned(this ILogger logger, string commandeId, Guid livreurId, string motif);

    [LoggerMessage(EventId = 2010, EventName = "MissionReprise", Level = LogLevel.Information,
        Message = "Événement métier : mission {CommandeId} reprise par le livreur {LivreurId} (commande « {Statut} »)")]
    public static partial void MissionTakenOver(this ILogger logger, string commandeId, Guid livreurId, string statut);

    // ---------- Paiements (3xxx) : à appeler par le module Paiements ----------

    [LoggerMessage(EventId = 3001, EventName = "PaiementRecu", Level = LogLevel.Information,
        Message = "Événement métier : paiement reçu pour la commande {CommandeId} : {MontantFcfa} FCFA via {MoyenPaiement}, transaction {TransactionId}")]
    public static partial void PaymentReceived(this ILogger logger, string commandeId, decimal montantFcfa, string moyenPaiement, string transactionId);

    /// <summary>Webhook du prestataire refusé (signature invalide, montant incohérent, rejeu…) : à surveiller.</summary>
    [LoggerMessage(EventId = 3002, EventName = "WebhookRejete", Level = LogLevel.Warning,
        Message = "Événement métier : webhook {Prestataire} rejeté : {Motif}")]
    public static partial void WebhookRejected(this ILogger logger, string prestataire, string motif);

    /// <summary>Chaque réponse de l'agrégateur, sans données personnelles (téléphone, e-mail, nom masqués).</summary>
    [LoggerMessage(EventId = 3003, EventName = "ReponseAgregateur", Level = LogLevel.Information,
        Message = "Événement métier : {Prestataire} {Operation} pour le paiement {PaiementReference} : HTTP {CodeHttp} {Reponse}")]
    public static partial void ProviderResponse(this ILogger logger, string prestataire, string operation, string paiementReference, int codeHttp, string reponse);

    [LoggerMessage(EventId = 3004, EventName = "PaiementEchoue", Level = LogLevel.Information,
        Message = "Événement métier : paiement {PaiementReference} de la commande {CommandeId} → {Statut}. Motif : {Motif}")]
    public static partial void PaymentNotCompleted(this ILogger logger, string paiementReference, string commandeId, string statut, string motif);

    [LoggerMessage(EventId = 3006, EventName = "PaiementRembourse", Level = LogLevel.Information,
        Message = "Événement métier : paiement {PaiementReference} de la commande {CommandeId} remboursé ({MontantFcfa} FCFA), noté par l'admin {AdminId}")]
    public static partial void PaymentRefunded(this ILogger logger, string paiementReference, string commandeId, decimal montantFcfa, Guid adminId);

    /// <summary>Montant différent ou paiement sur une commande close : un administrateur doit vérifier.</summary>
    [LoggerMessage(EventId = 3005, EventName = "AlertePaiement", Level = LogLevel.Warning,
        Message = "Événement métier : ALERTE paiement {PaiementReference} de la commande {CommandeId} : {Probleme} (attendu {Attendu} FCFA, reçu {Recu} FCFA)")]
    public static partial void PaymentAlert(this ILogger logger, string paiementReference, string commandeId, string probleme, decimal attendu, decimal? recu);

    [LoggerMessage(EventId = 1201, EventName = "OffreEnvoyee", Level = LogLevel.Information,
        Message = "Événement métier : offre {OffreId} envoyée en validation par le magasin {MagasinId}")]
    public static partial void OfferSubmitted(this ILogger logger, Guid offreId, Guid magasinId);

    [LoggerMessage(EventId = 1202, EventName = "DecisionOffre", Level = LogLevel.Information,
        Message = "Événement métier : offre {OffreId} du magasin {MagasinNom} → {Decision}. Motif : {Motif}")]
    public static partial void OfferDecisionTaken(this ILogger logger, Guid offreId, string magasinNom, string decision, string motif);
}
