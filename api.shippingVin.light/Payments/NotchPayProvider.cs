using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using api.shippingVin.light.Observability;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Payments;

/// <summary>
/// Section « NotchPay ». Les clés ne sont jamais dans le code ni dans appsettings : user-secrets en local,
/// variables d'environnement en production (NotchPay__PublicKey, NotchPay__WebhookHash).
/// Clés de test (bac à sable) ou de production selon l'environnement choisi dans le tableau de bord Notch Pay.
/// </summary>
public sealed class NotchPayOptions
{
    public const string SectionName = "NotchPay";

    public string BaseUrl { get; set; } = "https://api.notchpay.co";

    /// <summary>Clé publique (en-tête Authorization).</summary>
    public string PublicKey { get; set; } = string.Empty;

    /// <summary>Clé de hachage des webhooks (signature HMAC-SHA256).</summary>
    public string WebhookHash { get; set; } = string.Empty;

    public string Currency { get; set; } = "XAF";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(PublicKey);
}

/// <summary>
/// Notch Pay (https://developer.notchpay.co) : POST /payments (création), POST /payments/{reference} (demande
/// Mobile Money sur le téléphone, canaux cm.mtn / cm.orange), GET /payments/{reference} (vérification),
/// webhooks signés X-Notch-Signature = HMAC-SHA256 hexadécimal du corps brut.
/// Chaque réponse est journalisée sans données personnelles (téléphone, e-mail, nom masqués).
/// </summary>
public sealed class NotchPayProvider(HttpClient http, IOptions<NotchPayOptions> options, ILogger<NotchPayProvider> logger) : IPaymentProvider
{
    public const string ProviderName = "NotchPay";
    private const string Unavailable = "Le paiement Mobile Money est momentanément indisponible.";

    private readonly NotchPayOptions _options = options.Value;

    public string Name => ProviderName;

    public string SignatureHeader => "X-Notch-Signature";

    public async Task<ProviderResult> InitiateAsync(PaymentInitiation payment, CancellationToken cancellationToken)
    {
        if (!_options.IsConfigured)
        {
            logger.LogWarning("Notch Pay n'est pas configuré (NotchPay:PublicKey manquante) : paiement {Reference} refusé.", payment.ProviderReference);
            return new ProviderResult(ProviderOutcome.Failed, null, null, Unavailable);
        }

        var created = await SendAsync(HttpMethod.Post, "/payments", "creation", payment.ProviderReference, new
        {
            amount = payment.Amount,
            currency = _options.Currency,
            reference = payment.ProviderReference,
            description = payment.Description,
            phone = payment.Phone,
            customer = new { phone = payment.Phone },
        }, cancellationToken);
        if (created.Outcome == ProviderOutcome.Failed)
        {
            return created;
        }

        // Demande de validation envoyée sur le téléphone du client.
        var channel = payment.Method == PaymentMethod.OrangeMoney ? "cm.orange" : "cm.mtn";
        return await SendAsync(HttpMethod.Post, $"/payments/{Uri.EscapeDataString(payment.ProviderReference)}", "demande", payment.ProviderReference,
            new { channel, data = new { phone = payment.Phone } }, cancellationToken);
    }

    public Task<ProviderResult> VerifyAsync(string providerReference, CancellationToken cancellationToken) =>
        _options.IsConfigured
            ? SendAsync(HttpMethod.Get, $"/payments/{Uri.EscapeDataString(providerReference)}", "verification", providerReference, null, cancellationToken)
            : Task.FromResult(new ProviderResult(ProviderOutcome.Pending, null, null, null));

    public bool VerifyWebhookSignature(ReadOnlySpan<byte> body, string? signature)
    {
        if (string.IsNullOrWhiteSpace(_options.WebhookHash) || string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(_options.WebhookHash), body);
        byte[] received;
        try
        {
            received = Convert.FromHexString(signature.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(expected, received);
    }

    public ProviderNotification? ParseWebhook(ReadOnlySpan<byte> body)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return null;
        }

        var type = root?["type"]?.GetValue<string>() ?? root?["event"]?.GetValue<string>();
        var data = root?["data"];
        var reference = data?["reference"]?.GetValue<string>();
        if (type is null || !type.StartsWith("payment.", StringComparison.Ordinal) || reference is null)
        {
            return null;
        }

        var raw = Encoding.UTF8.GetString(body);
        logger.ProviderResponse(ProviderName, "webhook " + type, reference, 200, PaymentLogSanitizer.Sanitize(raw));
        return new ProviderNotification(reference, ResultOf(data!, raw));
    }

    private async Task<ProviderResult> SendAsync(
        HttpMethod method, string path, string operation, string reference, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, _options.BaseUrl.TrimEnd('/') + path);
        request.Headers.TryAddWithoutValidation("Authorization", _options.PublicKey);
        request.Headers.Accept.ParseAdd("application/json");
        if (body is not null)
        {
            // Corps avec sa longueur (Content-Length) : JsonContent l'enverrait « par morceaux », que certains
            // serveurs refusent.
            request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        }

        string raw;
        int status;
        try
        {
            using var response = await http.SendAsync(request, cancellationToken);
            status = (int)response.StatusCode;
            raw = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Notch Pay injoignable ({Operation}) pour le paiement {Reference}", operation, reference);
            // Vérification : on ne sait pas, on réessaiera. Création : rien n'a été demandé au client.
            return new ProviderResult(operation == "verification" ? ProviderOutcome.Pending : ProviderOutcome.Failed, null, null, Unavailable);
        }

        logger.ProviderResponse(ProviderName, operation, reference, status, PaymentLogSanitizer.Sanitize(raw));

        JsonNode? root = null;
        try
        {
            root = JsonNode.Parse(raw);
        }
        catch (JsonException)
        {
        }

        if (status is < 200 or >= 300)
        {
            var message = root?["message"]?.GetValue<string>();
            return new ProviderResult(operation == "verification" ? ProviderOutcome.Pending : ProviderOutcome.Failed, null, raw,
                string.IsNullOrWhiteSpace(message) ? Unavailable : $"Paiement refusé : {message}");
        }

        var transaction = root?["transaction"];
        return transaction is null
            ? new ProviderResult(ProviderOutcome.Pending, null, raw, null)
            : ResultOf(transaction, raw);
    }

    /// <summary>Statuts Notch Pay : pending, processing, complete, failed, canceled, expired.</summary>
    public static ProviderResult ResultOf(JsonNode transaction, string raw)
    {
        var status = transaction["status"]?.GetValue<string>()?.ToLowerInvariant();
        decimal? amount = transaction["amount"] is JsonValue value && value.TryGetValue<decimal>(out var a) ? a : null;
        return status switch
        {
            "complete" => new ProviderResult(ProviderOutcome.Succeeded, amount, raw, null),
            "failed" => new ProviderResult(ProviderOutcome.Failed, amount, raw, "Paiement refusé par l'opérateur (solde insuffisant ou code incorrect)."),
            "canceled" => new ProviderResult(ProviderOutcome.Failed, amount, raw, "Paiement annulé sur le téléphone."),
            "expired" => new ProviderResult(ProviderOutcome.Expired, amount, raw, "Le paiement n'a pas été validé à temps sur le téléphone."),
            _ => new ProviderResult(ProviderOutcome.Pending, amount, raw, null),
        };
    }
}

/// <summary>Retire les données personnelles d'une réponse d'agrégateur avant de la journaliser.</summary>
public static class PaymentLogSanitizer
{
    private static readonly string[] SensitiveKeys = ["phone", "email", "name", "account", "msisdn", "customer"];

    public static string Sanitize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        try
        {
            var node = JsonNode.Parse(raw);
            Mask(node);
            return node?.ToJsonString() ?? string.Empty;
        }
        catch (JsonException)
        {
            return "(réponse non JSON)";
        }
    }

    private static void Mask(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var key in obj.Select(p => p.Key).ToList())
                {
                    if (SensitiveKeys.Any(k => key.Contains(k, StringComparison.OrdinalIgnoreCase)) && obj[key] is not JsonObject and not JsonArray)
                    {
                        obj[key] = SensitiveDataMasker.Mask;
                    }
                    else
                    {
                        Mask(obj[key]);
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    Mask(item);
                }

                break;
        }
    }
}
