using api.shippingVin.light.Auth;
using api.shippingVin.light.Observability;
using api.shippingVin.light.Payments;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Serilog;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Payments;

namespace api.shippingVin.light.Controllers;

/// <summary>Paiement Mobile Money (écran 10) et webhook de l'agrégateur.</summary>
[ApiController]
[Produces("application/json")]
[Tags("Paiements")]
public sealed class PaymentsController(PaymentService payments, IPaymentProvider paymentProvider, IDiagnosticContext diagnostic) : ControllerBase
{
    /// <summary>
    /// « Payer maintenant » : seulement en attente de paiement (magasin ET livreur d'accord). Envoie la demande à
    /// l'opérateur ; le client valide sur son téléphone et le résultat arrive en temps réel (pas de « J'ai validé »).
    /// </summary>
    [HttpPost(ApiRoutes.Payments.Initiate)]
    [Authorize(Roles = AppRoles.Client)]
    [ProducesResponseType<InitiatePaymentResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<InitiatePaymentResponse> Initiate(string reference, InitiatePaymentRequest request, CancellationToken cancellationToken)
    {
        using var _ = RequestLogContext.SetOrder(diagnostic, reference);
        return await payments.InitiateAsync(reference, User.GetUserId(), request, cancellationToken);
    }

    /// <summary>
    /// Webhook de l'agrégateur (ex. /payments/webhooks/notchpay). Signature HMAC invalide : 401, aucun effet.
    /// Une même transaction reçue deux fois n'a qu'un seul effet.
    /// </summary>
    [HttpPost(ApiRoutes.Payments.Webhook)]
    [AllowAnonymous]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> Webhook(string provider, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, cancellationToken);
        var signature = Request.Headers[paymentProvider.SignatureHeader].FirstOrDefault();

        var result = await payments.HandleWebhookAsync(provider, buffer.ToArray(), signature, cancellationToken);
        return result == WebhookResult.Rejected ? Unauthorized() : Ok();
    }
}
