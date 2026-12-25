using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Payments;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit des paiements du client connecté (rôle Client).</summary>
[Headers("Authorization: Bearer")]
public interface IPaymentsApi
{
    /// <summary>
    /// « Payer maintenant » (Mobile Money) : envoie la demande à l'opérateur ; le client valide sur son téléphone.
    /// Possible seulement en attente de paiement (après l'accord du magasin et d'un livreur).
    /// Le résultat arrive ensuite en temps réel (<c>PaymentStatusChanged</c>) : pas de bouton « J'ai validé ».
    /// Erreurs possibles (code) : payment_not_allowed, payment_on_delivery, payment_in_progress (409).
    /// </summary>
    [Post("/" + ApiRoutes.Payments.Initiate)]
    Task<InitiatePaymentResponse> InitiateAsync(string reference, [Body] InitiatePaymentRequest request, CancellationToken cancellationToken = default);
}
