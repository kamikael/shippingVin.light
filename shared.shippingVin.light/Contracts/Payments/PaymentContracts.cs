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
public sealed record InitiatePaymentResponse(string Reference, PaymentStatus Status, string Message);

public static class PaymentMessages
{
    public const string ValidateOnPhone = "Validez le paiement sur votre téléphone.";
}
