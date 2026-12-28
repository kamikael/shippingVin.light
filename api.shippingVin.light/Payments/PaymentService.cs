using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Observability;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Validation;

namespace api.shippingVin.light.Payments;

public enum WebhookResult
{
    /// <summary>Signature absente ou invalide : 401, aucun effet.</summary>
    Rejected,
    /// <summary>Événement sans rapport avec un de nos paiements : 200, rien à faire.</summary>
    Ignored,
    Processed,
    /// <summary>Déjà traité (webhook rejoué) : 200, aucun nouvel effet.</summary>
    AlreadyProcessed,
}

/// <summary>
/// Paiement Mobile Money d'une commande : le client valide sur son téléphone, l'agrégateur confirme (webhook signé
/// ou vérification), jamais le client. Succès : la commande passe Payée puis En préparation. Échec : elle reste en
/// attente de paiement (nouvel essai ou paiement à la livraison). Montant différent : commande bloquée, admin alerté.
/// </summary>
public sealed class PaymentService(
    AppDbContext db,
    IPaymentProvider provider,
    IOrderNotifier notifier,
    TimeProvider time,
    IOptions<PhoneOptions> phoneOptions,
    ILogger<PaymentService> logger)
{
    /// <summary>Le filet de sécurité interroge l'agrégateur pour les paiements en attente depuis plus longtemps.</summary>
    public static readonly TimeSpan VerifyAfter = TimeSpan.FromMinutes(2);

    /// <summary>Paiement toujours en attente après ce délai : expiré (le client peut réessayer).</summary>
    public static readonly TimeSpan PendingTimeout = TimeSpan.FromMinutes(10);

    public async Task<InitiatePaymentResponse> InitiateAsync(
        string reference, Guid clientId, InitiatePaymentRequest request, CancellationToken cancellationToken)
    {
        var order = await db.Orders.Include(o => o.Payments)
            .SingleOrDefaultAsync(o => o.Reference == reference && o.ClientId == clientId, cancellationToken)
            ?? throw ApiException.NotFound("Commande introuvable.", "order_not_found");

        if (!OrderStateMachine.IsMobileMoney(order.PaymentMethod))
        {
            throw ApiException.Conflict("Cette commande se paie à la livraison.", "payment_on_delivery");
        }

        if (!OrderStateMachine.CanPay(order.Status))
        {
            throw ApiException.Conflict(
                $"Le paiement n'est pas possible : la commande est « {OrderStateMachine.Label(order.Status)} ». "
                + "Il s'ouvre quand le magasin et un livreur ont accepté.", "payment_not_allowed");
        }

        if (order.Payments.Any(p => p.Status == PaymentStatus.AwaitingConfirmation))
        {
            throw ApiException.Conflict("Un paiement attend déjà votre validation sur votre téléphone.", "payment_in_progress");
        }

        if (!PhoneNumbers.TryNormalize(request.PhoneNumber, phoneOptions.Value.DefaultCountryCode, out var phone))
        {
            throw ApiException.BadRequest("Numéro Mobile Money invalide.", "invalid_phone");
        }

        var payment = new Payment
        {
            OrderId = order.Id,
            Method = order.PaymentMethod,
            Amount = order.Total,
            Status = PaymentStatus.AwaitingConfirmation,
            PayerPhone = phone,
            Provider = provider.Name,
            ProviderReference = $"{order.Reference}-{Guid.CreateVersion7():N}",
        };
        db.Payments.Add(payment);
        await db.SaveChangesAsync(cancellationToken); // enregistré avant l'appel : un webhook rapide le retrouve

        var result = await provider.InitiateAsync(
            new PaymentInitiation(payment.ProviderReference, payment.Amount, payment.Method, phone, $"Commande {order.Reference} BOIT EXPRESS"),
            cancellationToken);

        payment.RawResponse = result.RawResponse ?? payment.RawResponse;
        if (result.Outcome is ProviderOutcome.Failed or ProviderOutcome.Expired)
        {
            payment.Status = result.Outcome == ProviderOutcome.Failed ? PaymentStatus.Failed : PaymentStatus.Expired;
            payment.ErrorMessage = Truncate(result.ErrorMessage);
            logger.PaymentNotCompleted(payment.ProviderReference, order.Reference, payment.Status.ToString(), payment.ErrorMessage ?? "-");
        }

        await db.SaveChangesAsync(cancellationToken);

        if (result.Outcome == ProviderOutcome.Succeeded)
        {
            await ApplyAsync(payment.ProviderReference, result, cancellationToken); // validation immédiate (rare)
        }

        return new InitiatePaymentResponse(payment.ProviderReference, payment.Status, MessageFor(payment),
            payment.Status == PaymentStatus.AwaitingConfirmation ? payment.CreatedAt + PendingTimeout : null);
    }

    /// <summary>Webhook de l'agrégateur : signature vérifiée d'abord (sinon aucun effet), puis traitement idempotent.</summary>
    public async Task<WebhookResult> HandleWebhookAsync(string providerName, byte[] body, string? signature, CancellationToken cancellationToken)
    {
        if (!string.Equals(providerName, provider.Name, StringComparison.OrdinalIgnoreCase)
            || !provider.VerifyWebhookSignature(body, signature))
        {
            logger.WebhookRejected(providerName, signature is null ? "signature absente" : "signature invalide");
            return WebhookResult.Rejected;
        }

        var notification = provider.ParseWebhook(body);
        if (notification is null)
        {
            return WebhookResult.Ignored;
        }

        return await ApplyAsync(notification.ProviderReference, notification.Result, cancellationToken);
    }

    /// <summary>
    /// Filet de sécurité (toutes les minutes) : paiements en attente depuis plus de 2 minutes → on demande à
    /// l'agrégateur. Toujours en attente après 10 minutes → expiré.
    /// </summary>
    public async Task<int> VerifyPendingAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var limit = now - VerifyAfter;
        var pending = await db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.AwaitingConfirmation && p.CreatedAt <= limit && p.ProviderReference != null)
            .Select(p => new { p.ProviderReference, p.CreatedAt })
            .ToListAsync(cancellationToken);

        var changed = 0;
        foreach (var payment in pending)
        {
            var result = await provider.VerifyAsync(payment.ProviderReference!, cancellationToken);
            if (result.Outcome == ProviderOutcome.Pending && payment.CreatedAt <= now - PendingTimeout)
            {
                result = result with { Outcome = ProviderOutcome.Expired, ErrorMessage = "Le paiement n'a pas été validé à temps sur le téléphone." };
            }

            if (result.Outcome != ProviderOutcome.Pending
                && await ApplyAsync(payment.ProviderReference!, result, cancellationToken) == WebhookResult.Processed)
            {
                changed++;
            }
        }

        return changed;
    }

    /// <summary>
    /// Applique un résultat de l'agrégateur une seule fois : un paiement déjà confirmé ou en échec n'est plus modifié
    /// (webhook rejoué, webhook et vérification en même temps).
    /// </summary>
    public async Task<WebhookResult> ApplyAsync(string providerReference, ProviderResult result, CancellationToken cancellationToken)
    {
        if (result.Outcome == ProviderOutcome.Pending)
        {
            return WebhookResult.Ignored;
        }

        db.ChangeTracker.Clear();
        var payment = await db.Payments
            .Include(p => p.Order).ThenInclude(o => o.Store)
            .Include(p => p.Order).ThenInclude(o => o.Lines)
            .Include(p => p.Order).ThenInclude(o => o.Deliveries).ThenInclude(d => d.Driver).ThenInclude(d => d.User)
            .AsSplitQuery()
            .SingleOrDefaultAsync(p => p.ProviderReference == providerReference, cancellationToken);
        if (payment is null)
        {
            logger.LogWarning("Résultat de paiement pour une référence inconnue {PaiementReference} : ignoré.", providerReference);
            return WebhookResult.Ignored;
        }

        if (payment.Status != PaymentStatus.AwaitingConfirmation)
        {
            return WebhookResult.AlreadyProcessed;
        }

        var order = payment.Order;
        var before = order.Status;
        var now = time.GetUtcNow().UtcDateTime;
        string? alert = null;
        payment.RawResponse = result.RawResponse ?? payment.RawResponse;

        if (result.Outcome is ProviderOutcome.Failed or ProviderOutcome.Expired)
        {
            payment.Status = result.Outcome == ProviderOutcome.Failed ? PaymentStatus.Failed : PaymentStatus.Expired;
            payment.ErrorMessage = Truncate(result.ErrorMessage);
            // La commande reste en attente de paiement : nouvel essai ou paiement à la livraison.
        }
        else
        {
            payment.ConfirmedAt = now;
            payment.Status = PaymentStatus.Paid;
            if (order.Status != OrderStatus.AwaitingPayment)
            {
                payment.Status = PaymentStatus.RefundPending; // argent reçu sur une commande close (expirée, annulée…)
                alert = $"paiement reçu alors que la commande est « {OrderStateMachine.Label(order.Status)} » : à rembourser";
            }
            else if (result.Amount is { } received && received != payment.Amount || payment.Amount != order.Total)
            {
                order.Status = OrderStatus.PaymentReview;
                alert = "montant payé différent du total de la commande : commande bloquée";
                payment.ErrorMessage = Truncate($"Montant reçu {result.Amount} FCFA, attendu {order.Total} FCFA.");
            }
            else
            {
                OrderStateMachine.EnsureCanTransition(order.Status, OrderStatus.Paid, order.PaymentMethod);
                order.PaidAt = now;
                order.Status = OrderStatus.Preparing; // Payée puis En préparation : le magasin prépare
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken); // Version de la commande : un traitement concurrent échoue ici
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || DbErrors.IsUniqueViolation(ex))
        {
            return WebhookResult.AlreadyProcessed;
        }

        if (payment.Status is PaymentStatus.Failed or PaymentStatus.Expired)
        {
            logger.PaymentNotCompleted(providerReference, order.Reference, payment.Status.ToString(), payment.ErrorMessage ?? "-");
        }

        if (alert is not null)
        {
            logger.PaymentAlert(providerReference, order.Reference, alert, order.Total, result.Amount);
            await notifier.AlertAdminsAsync(new PaymentAlertEvent(order.Reference, providerReference, order.Total, result.Amount, alert, now), cancellationToken);
        }

        await notifier.NotifyPaymentAsync(order.ClientId,
            new PaymentStatusChangedEvent(order.Reference, payment.Status, MessageFor(payment), now), cancellationToken);
        if (order.Status != before)
        {
            await notifier.NotifyAsync(new OrderChange(order, before, null, order.Store.Id, order.Store.Name, order.Store.Address,
                order.Store.CityId, now), cancellationToken);
        }

        return WebhookResult.Processed;
    }

    /// <summary>
    /// « Marquer comme remboursée » (admin, après le remboursement fait chez l'agrégateur) : date et admin enregistrés,
    /// client prévenu ; la commande sort de « À rembourser ». Seulement un paiement « à rembourser » (sinon 409).
    /// </summary>
    public async Task<string> MarkRefundedAsync(Guid paymentId, Guid adminId, CancellationToken cancellationToken)
    {
        var payment = await db.Payments.Include(p => p.Order)
            .SingleOrDefaultAsync(p => p.Id == paymentId, cancellationToken)
            ?? throw ApiException.NotFound("Paiement introuvable.", "payment_not_found");

        if (payment.Status != PaymentStatus.RefundPending)
        {
            throw ApiException.Conflict("Ce paiement n'est pas à rembourser (déjà remboursé ou jamais encaissé).", "refund_not_pending");
        }

        var now = time.GetUtcNow().UtcDateTime;
        payment.Status = PaymentStatus.Refunded;
        payment.RefundedAt = now;
        payment.RefundedById = adminId;
        await db.SaveChangesAsync(cancellationToken); // Status : jeton de concurrence (deux admins en même temps → 409)

        logger.PaymentRefunded(payment.ProviderReference ?? payment.Id.ToString(), payment.Order.Reference, payment.Amount, adminId);
        await notifier.NotifyPaymentAsync(payment.Order.ClientId, new PaymentStatusChangedEvent(payment.Order.Reference, PaymentStatus.Refunded,
            $"Votre paiement de {payment.Amount:N0} FCFA a été remboursé sur {(payment.Method == PaymentMethod.OrangeMoney ? "Orange Money" : "MTN MoMo")}.",
            now), cancellationToken);
        return payment.Order.Reference;
    }

    public static string MessageFor(Payment payment) => payment.Status switch
    {
        PaymentStatus.AwaitingConfirmation => PaymentMessages.ValidateOnPhone,
        PaymentStatus.Paid when payment.ErrorMessage is null => "Paiement reçu : le magasin prépare votre commande.",
        PaymentStatus.Paid => "Paiement reçu : nous vérifions le montant, un conseiller vous contacte si besoin.",
        PaymentStatus.RefundPending => "Paiement reçu après la fin de la commande : vous serez remboursé.",
        _ => $"{payment.ErrorMessage ?? "Le paiement n'a pas abouti."} {PaymentMessages.RetryOrPayOnDelivery}",
    };

    private static string? Truncate(string? text) =>
        text is null ? null : text.Length > Payment.ErrorMessageMaxLength ? text[..Payment.ErrorMessageMaxLength] : text;
}

/// <summary>Toutes les minutes : vérifie auprès de l'agrégateur les paiements restés en attente (webhook perdu).</summary>
public sealed class PaymentVerificationWorker(IServiceScopeFactory scopes, ILogger<PaymentVerificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PaymentService>().VerifyPendingAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Vérification des paiements en attente : échec, nouvel essai dans une minute.");
            }
        }
    }
}
