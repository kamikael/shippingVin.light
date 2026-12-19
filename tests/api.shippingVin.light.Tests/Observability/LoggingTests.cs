using System.Security.Claims;
using api.shippingVin.light.Auth;
using api.shippingVin.light.Observability;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace api.shippingVin.light.Tests.Observability;

public class LoggingTests
{
    private sealed class CollectingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];
        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    private static (Serilog.ILogger Logger, CollectingSink Sink) CreateLogger()
    {
        var sink = new CollectingSink();
        var logger = new LoggerConfiguration()
            .MinimumLevel.Verbose()
            .Enrich.FromLogContext()
            .Enrich.With<SensitiveDataMasker>()
            .WriteTo.Sink(sink)
            .CreateLogger();
        return (logger, sink);
    }

    // ---------- Masquage ----------

    [Fact]
    public void Secret_properties_are_masked_in_properties_and_rendered_message()
    {
        var (logger, sink) = CreateLogger();

        logger.Information("Connexion {Identifier} avec {Password}, jeton {RefreshToken}, {ClientSecret}",
            "client@test.local", "MotDePasse42", "abc123refresh", "s3cr3t");

        var e = Assert.Single(sink.Events);
        var rendered = e.RenderMessage();
        Assert.DoesNotContain("MotDePasse42", rendered);
        Assert.DoesNotContain("abc123refresh", rendered);
        Assert.DoesNotContain("s3cr3t", rendered);
        Assert.Contains("client@test.local", rendered);
        Assert.Equal("\"***\"", e.Properties["Password"].ToString());
    }

    [Fact]
    public void Nested_objects_are_masked()
    {
        var (logger, sink) = CreateLogger();

        logger.Information("Requête {@Request}", new { Identifier = "jean", Password = "MotDePasse42", Card = new { CardNumber = "4111111111111111" } });

        var text = Assert.Single(sink.Events).RenderMessage();
        Assert.DoesNotContain("MotDePasse42", text);
        Assert.DoesNotContain("4111111111111111", text);
        Assert.Contains("jean", text);
    }

    [Fact]
    public void Phone_numbers_keep_only_the_last_three_digits()
    {
        var (logger, sink) = CreateLogger();

        logger.Information("Paiement depuis {PayerPhone} pour {PhoneNumber}", "+237 670 000 123", "+237690000001");

        var e = Assert.Single(sink.Events);
        Assert.Equal("\"***123\"", e.Properties["PayerPhone"].ToString());
        Assert.Equal("\"***001\"", e.Properties["PhoneNumber"].ToString());
    }

    [Theory]
    [InlineData("Authorization: Bearer abcdef.ghijkl.mnopqr", "abcdef.ghijkl")]
    [InlineData("jeton eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U", "eyJhbGciOiJIUzI1NiJ9")]
    [InlineData("carte 4111 1111 1111 1111 refusée", "4111 1111 1111 1111")]
    public void Secrets_in_free_text_are_masked(string text, string secret)
    {
        var masked = SensitiveDataMasker.MaskText(text);

        Assert.DoesNotContain(secret, masked);
        Assert.Contains(SensitiveDataMasker.Mask, masked);
    }

    [Fact]
    public void Card_number_keeps_last_four_digits()
    {
        Assert.Equal("carte ***1111", SensitiveDataMasker.MaskText("carte 4111111111111111"));
    }

    [Theory]
    [InlineData("commande 1234567890123456 non trouvée")] // 16 chiffres mais pas une carte (Luhn faux)
    [InlineData("magasin 01a29061-abad-7a81-86c3-164a9a714df3")]
    [InlineData("commande 41111111-1111-1111-1111-111111111111")] // GUID tout en chiffres
    [InlineData("/api/v1/orders/4111111111111111x")]
    [InlineData("court")]
    public void Ordinary_text_is_left_untouched(string text)
    {
        Assert.Same(text, SensitiveDataMasker.MaskText(text));
    }

    [Theory]
    [InlineData("Password", true)]
    [InlineData("NewPassword", true)]
    [InlineData("accessToken", true)]
    [InlineData("MotDePasse", true)]
    [InlineData("Authorization", true)]
    [InlineData("CardNumber", true)]
    [InlineData("RequestPath", false)]
    [InlineData("StoreId", false)]
    [InlineData("UtilisateurId", false)]
    public void Secret_property_names(string name, bool secret)
    {
        Assert.Equal(secret, SensitiveDataMasker.IsSecretName(name));
    }

    // ---------- Contexte de requête ----------

    [Fact]
    public void Request_context_adds_request_user_and_order_ids()
    {
        var (logger, sink) = CreateLogger();
        var userId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var context = new DefaultHttpContext { TraceIdentifier = "0HTEST:00000001" };
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AuthClaims.Subject, userId.ToString())], "Bearer"));
        context.Request.RouteValues["orderId"] = orderId.ToString();

        using (RequestLogContext.Push(context))
        {
            logger.Error("Plantage");
        }
        logger.Information("Après la requête");

        var inside = sink.Events[0];
        Assert.Equal("\"0HTEST:00000001\"", inside.Properties[RequestLogContext.RequestId].ToString());
        Assert.Equal(userId.ToString(), inside.Properties[RequestLogContext.UtilisateurId].ToString());
        Assert.Equal($"\"{orderId}\"", inside.Properties[RequestLogContext.CommandeId].ToString());
        Assert.Empty(sink.Events[1].Properties);
    }

    [Fact]
    public void Anonymous_request_has_only_the_request_id()
    {
        var (logger, sink) = CreateLogger();
        var context = new DefaultHttpContext { TraceIdentifier = "0HTEST:00000002" };

        using (RequestLogContext.Push(context))
        {
            logger.Warning("Anonyme");
        }

        var e = Assert.Single(sink.Events);
        Assert.True(e.Properties.ContainsKey(RequestLogContext.RequestId));
        Assert.False(e.Properties.ContainsKey(RequestLogContext.UtilisateurId));
        Assert.False(e.Properties.ContainsKey(RequestLogContext.CommandeId));
    }

    // ---------- Événements métier ----------

    [Fact]
    public void Business_events_carry_a_stable_event_name_and_ids()
    {
        var (serilog, sink) = CreateLogger();
        using var factory = new SerilogLoggerFactory(serilog);
        var logger = factory.CreateLogger("Commandes");
        var orderId = Guid.NewGuid();

        logger.OrderCreated(orderId, Guid.NewGuid(), Guid.NewGuid(), 25_000m);
        logger.WebhookRejected("MTN MoMo", "signature invalide");

        Assert.Equal(2, sink.Events.Count);
        Assert.Contains("CommandeCreee", sink.Events[0].Properties["EventId"].ToString());
        Assert.Equal(orderId.ToString(), sink.Events[0].Properties["CommandeId"].ToString());
        Assert.Equal(LogEventLevel.Warning, sink.Events[1].Level);
        Assert.Contains("WebhookRejete", sink.Events[1].Properties["EventId"].ToString());
    }

    [Fact]
    public void Payment_event_hides_card_numbers()
    {
        var (serilog, sink) = CreateLogger();
        using var factory = new SerilogLoggerFactory(serilog);

        factory.CreateLogger("Paiements").PaymentReceived(Guid.NewGuid(), 25_000m, "Carte", "4111111111111111");

        var text = Assert.Single(sink.Events).RenderMessage();
        Assert.DoesNotContain("4111111111111111", text);
        Assert.Contains("25000", text);
    }
}
