using api.shippingVin.light.Payments;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Payments;

/// <summary>
/// Tests contre le VRAI bac à sable Notch Pay (réseau). Ignorés tant qu'on ne les demande pas :
/// <list type="number">
/// <item>clés de test dans les secrets de l'API (les mêmes que l'API) :
///   <c>dotnet user-secrets set "NotchPay:PublicKey" "pk_test_…" --project api.shippingVin.light</c></item>
/// <item>lancer : <c>NOTCHPAY_SANDBOX=1 dotnet test --filter "FullyQualifiedName~NotchPaySandbox"</c>
///   (PowerShell : <c>$env:NOTCHPAY_SANDBOX=1; dotnet test --filter …</c>).</item>
/// </list>
/// Numéros de test documentés par Notch Pay (MTN, +23767…) : 000 succès, 001 solde insuffisant, 002 autre échec,
/// 003 délai dépassé, 004 annulé par le client. Les webhooks, eux, se testent avec ngrok (voir tests/e2e).
/// </summary>
public sealed class NotchPaySandboxTests
{
    private static readonly TimeSpan WaitForResult = TimeSpan.FromMinutes(2);

    [NotchPaySandboxFact]
    public async Task Success_number_is_confirmed_by_the_sandbox()
    {
        var (provider, reference) = await StartAsync("+237670000000");

        var result = await WaitAsync(provider, reference);

        Assert.Equal(ProviderOutcome.Succeeded, result.Outcome);
        Assert.Equal(Amount, result.Amount);
    }

    [NotchPaySandboxFact]
    public async Task Insufficient_funds_number_is_refused()
    {
        var (provider, reference) = await StartAsync("+237670000001");

        var result = await WaitAsync(provider, reference);

        Assert.Equal(ProviderOutcome.Failed, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [NotchPaySandboxFact]
    public async Task Cancelled_by_the_client_number_is_refused()
    {
        var (provider, reference) = await StartAsync("+237670000004");

        Assert.Equal(ProviderOutcome.Failed, (await WaitAsync(provider, reference)).Outcome);
    }

    [NotchPaySandboxFact]
    public async Task Timeout_number_never_succeeds()
    {
        var (provider, reference) = await StartAsync("+237670000003");

        var result = await WaitAsync(provider, reference);

        Assert.NotEqual(ProviderOutcome.Succeeded, result.Outcome); // en attente puis expiré (notre filet le passe à « expiré »)
    }

    [NotchPaySandboxFact]
    public async Task Bad_key_is_refused_without_charging()
    {
        var provider = Provider(publicKey: "pk_test_cle_invalide");

        var result = await provider.InitiateAsync(Payment("+237670000000"), default);

        Assert.Equal(ProviderOutcome.Failed, result.Outcome);
    }

    // ---------- Outils ----------

    private const decimal Amount = 100;

    private static PaymentInitiation Payment(string phone) =>
        new($"BX-TEST-{Guid.NewGuid():N}", Amount, PaymentMethod.MtnMobileMoney, phone, "Test bac à sable BOIT EXPRESS");

    private static async Task<(NotchPayProvider Provider, string Reference)> StartAsync(string phone)
    {
        var provider = Provider();
        var payment = Payment(phone);
        var started = await provider.InitiateAsync(payment, default);
        Assert.True(started.Outcome == ProviderOutcome.Pending, $"Lancement refusé : {started.ErrorMessage} {started.RawResponse}");
        return (provider, payment.ProviderReference);
    }

    /// <summary>Interroge le bac à sable jusqu'au résultat (comme le filet de sécurité de l'API).</summary>
    private static async Task<ProviderResult> WaitAsync(NotchPayProvider provider, string reference)
    {
        var deadline = DateTime.UtcNow + WaitForResult;
        ProviderResult result;
        do
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            result = await provider.VerifyAsync(reference, default);
        }
        while (result.Outcome == ProviderOutcome.Pending && DateTime.UtcNow < deadline);

        return result;
    }

    private static NotchPayProvider Provider(string? publicKey = null)
    {
        var options = Sandbox.Options();
        if (publicKey is not null)
        {
            options.PublicKey = publicKey;
        }

        return new NotchPayProvider(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, Options.Create(options), NullLogger<NotchPayProvider>.Instance);
    }
}

/// <summary>Clés de test : secrets de l'API (NotchPay:PublicKey, NotchPay:WebhookHash) ou variables d'environnement NotchPay__….</summary>
internal static class Sandbox
{
    private const string ApiUserSecretsId = "21110177-aa72-45c0-b7a3-661a9494a0b6";

    public static NotchPayOptions Options()
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets(ApiUserSecretsId)
            .AddEnvironmentVariables()
            .Build();
        var options = new NotchPayOptions();
        configuration.GetSection(NotchPayOptions.SectionName).Bind(options);
        return options;
    }

    /// <summary>null si les tests du bac à sable peuvent tourner, sinon la raison de les ignorer.</summary>
    public static string? SkipReason()
    {
        if (Environment.GetEnvironmentVariable("NOTCHPAY_SANDBOX") != "1")
        {
            return "Bac à sable Notch Pay : lancer avec NOTCHPAY_SANDBOX=1 (voir NotchPaySandboxTests).";
        }

        return Options().IsConfigured ? null : "Bac à sable Notch Pay : clé NotchPay:PublicKey absente des secrets de l'API.";
    }
}

/// <summary>Test du vrai bac à sable : ignoré sans NOTCHPAY_SANDBOX=1 et sans clé de test.</summary>
public sealed class NotchPaySandboxFactAttribute : FactAttribute
{
    public NotchPaySandboxFactAttribute()
    {
        Skip = Sandbox.SkipReason();
        Timeout = 180_000;
    }
}
