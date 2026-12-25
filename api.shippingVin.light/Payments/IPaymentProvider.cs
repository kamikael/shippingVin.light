using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Payments;

/// <summary>Résultat donné par l'agrégateur pour une transaction.</summary>
public enum ProviderOutcome
{
    /// <summary>En attente : le client n'a pas encore validé sur son téléphone.</summary>
    Pending,
    Succeeded,
    /// <summary>Refusé par l'opérateur (solde insuffisant, annulé par le client…).</summary>
    Failed,
    /// <summary>Le client n'a pas validé à temps.</summary>
    Expired,
}

/// <param name="ProviderReference">Référence unique de la transaction (envoyée par nous, renvoyée par l'agrégateur).</param>
/// <param name="Phone">Numéro Mobile Money en E.164.</param>
public sealed record PaymentInitiation(string ProviderReference, decimal Amount, PaymentMethod Method, string Phone, string Description);

/// <param name="Amount">Montant annoncé par l'agrégateur (FCFA) ; null s'il ne le donne pas.</param>
/// <param name="RawResponse">Réponse brute (JSON), conservée sur le paiement.</param>
/// <param name="ErrorMessage">Motif d'échec à montrer au client.</param>
public sealed record ProviderResult(ProviderOutcome Outcome, decimal? Amount, string? RawResponse, string? ErrorMessage);

/// <summary>Notification reçue de l'agrégateur, signature déjà vérifiée.</summary>
public sealed record ProviderNotification(string ProviderReference, ProviderResult Result);

/// <summary>
/// Agrégateur de paiement Mobile Money (Notch Pay aujourd'hui). Le client valide sur son téléphone ;
/// seul l'agrégateur confirme : webhook signé ou vérification.
/// </summary>
public interface IPaymentProvider
{
    /// <summary>Nom enregistré sur le paiement et utilisé dans l'adresse du webhook (« notchpay »).</summary>
    string Name { get; }

    /// <summary>Envoie la demande de paiement : le client reçoit la demande de validation sur son téléphone.</summary>
    Task<ProviderResult> InitiateAsync(PaymentInitiation payment, CancellationToken cancellationToken);

    /// <summary>Demande à l'agrégateur où en est la transaction (filet de sécurité si le webhook n'arrive pas).</summary>
    Task<ProviderResult> VerifyAsync(string providerReference, CancellationToken cancellationToken);

    /// <summary>Signature HMAC du webhook valide ? Sinon : 401, aucun effet.</summary>
    bool VerifyWebhookSignature(ReadOnlySpan<byte> body, string? signature);

    /// <summary>Lit un webhook (signature déjà vérifiée) ; null si l'événement ne concerne pas un paiement.</summary>
    ProviderNotification? ParseWebhook(ReadOnlySpan<byte> body);

    /// <summary>En-tête HTTP qui porte la signature du webhook.</summary>
    string SignatureHeader { get; }
}
