using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Payments;

/// <summary>
/// « Payer maintenant » (Mobile Money), possible seulement quand le magasin ET un livreur ont accepté.
/// L'opérateur est celui de la commande (MTN ou Orange) ; <paramref name="PhoneNumber"/> : numéro à débiter.
/// </summary>
public sealed record InitiatePaymentRequest(string PhoneNumber);

/// <summary>Demande de paiement envoyée à l'opérateur : le client valide sur son téléphone.</summary>
/// <param name="Reference">Référence du paiement (à communiquer au support).</param>
/// <param name="Message">À afficher : <see cref="PaymentMessages.ValidateOnPhone"/>.</param>
/// <param name="ExpiresAt">Fin du délai de validation sur le téléphone (compte à rebours de l'écran 10) ; null si déjà terminé.</param>
public sealed record InitiatePaymentResponse(string Reference, PaymentStatus Status, string Message, DateTime? ExpiresAt = null);

public static class PaymentMessages
{
    public const string ValidateOnPhone = "Validez le paiement sur votre téléphone.";
    public const string RetryOrPayOnDelivery = "Réessayez, ou choisissez le paiement à la livraison.";
}

/// <summary>
/// Temps réel (<c>HubEvents.PaymentStatusChanged</c>, écran 10) : résultat d'une tentative de paiement.
/// Échec : la commande reste en attente de paiement, le client peut réessayer ou payer à la livraison.
/// </summary>
/// <param name="Reference">Référence de la commande (« BX-1048 »).</param>
/// <param name="Message">À afficher au client.</param>
public sealed record PaymentStatusChangedEvent(string Reference, PaymentStatus Status, string Message, DateTime ChangedAt);

/// <summary>Temps réel (<c>HubEvents.PaymentAlert</c>, admins) : paiement à vérifier.</summary>
/// <param name="ExpectedAmount">Total de la commande (FCFA).</param>
/// <param name="ReceivedAmount">Montant annoncé par l'agrégateur (FCFA) ; null s'il ne l'a pas donné.</param>
public sealed record PaymentAlertEvent(string Reference, string PaymentReference, decimal ExpectedAmount, decimal? ReceivedAmount, string Problem, DateTime At);
