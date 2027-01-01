using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Options;

namespace api.shippingVin.light.Push;

/// <summary>
/// Compte de service Firebase (console Firebase › Paramètres › Comptes de service). Secret : user-secrets ou variables
/// d'environnement, jamais dans Git. Sans lui, les notifications sont seulement journalisées.
/// </summary>
public sealed class FirebaseOptions
{
    public const string SectionName = "Firebase";

    /// <summary>Chemin du fichier JSON du compte de service.</summary>
    public string? ServiceAccountPath { get; set; }

    /// <summary>Ou son contenu JSON (hébergement sans fichier).</summary>
    public string? ServiceAccountJson { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ServiceAccountPath) || !string.IsNullOrWhiteSpace(ServiceAccountJson);
}

/// <summary>Envoie un message à des jetons FCM ; renvoie les jetons que Firebase déclare invalides (à supprimer).</summary>
public interface IPushSender
{
    Task<IReadOnlyList<string>> SendAsync(IReadOnlyList<string> tokens, PushMessage message, CancellationToken cancellationToken);
}

/// <summary>Firebase Cloud Messaging (Admin SDK).</summary>
public sealed class FirebasePushSender(FirebaseMessaging messaging) : IPushSender
{
    /// <summary>Canal Android des notifications de commande (créé par l'app).</summary>
    public const string AndroidChannelId = "orders";

    public static FirebasePushSender Create(FirebaseOptions options)
    {
#pragma warning disable CS0618 // GoogleCredential.FromFile/FromJson : compte de service fourni par l'exploitant, pas par un tiers
        var credential = string.IsNullOrWhiteSpace(options.ServiceAccountJson)
            ? GoogleCredential.FromFile(options.ServiceAccountPath)
            : GoogleCredential.FromJson(options.ServiceAccountJson);
#pragma warning restore CS0618
        var app = FirebaseApp.GetInstance("boitexpress") ?? FirebaseApp.Create(new AppOptions { Credential = credential }, "boitexpress");
        return new FirebasePushSender(FirebaseMessaging.GetMessaging(app));
    }

    public async Task<IReadOnlyList<string>> SendAsync(IReadOnlyList<string> tokens, PushMessage message, CancellationToken cancellationToken)
    {
#pragma warning disable CS0618 // Tokens : l'app envoie le jeton d'enregistrement FCM (FirebaseMessaging.getToken), toujours accepté
        var response = await messaging.SendEachForMulticastAsync(new MulticastMessage
        {
            Tokens = tokens,
            Notification = new Notification { Title = message.Title, Body = message.Body },
            Data = message.Data,
            Android = new AndroidConfig
            {
                Priority = Priority.High, // arrive tout de suite, même téléphone en veille
                Notification = new AndroidNotification { ChannelId = AndroidChannelId },
            },
            Apns = new ApnsConfig { Aps = new Aps { Sound = "default" } },
        }, cancellationToken);
#pragma warning restore CS0618

        return response.Responses
            .Select((r, i) => (r, Token: tokens[i]))
            .Where(x => x.r.Exception?.MessagingErrorCode is MessagingErrorCode.Unregistered or MessagingErrorCode.InvalidArgument
                or MessagingErrorCode.SenderIdMismatch)
            .Select(x => x.Token)
            .ToList();
    }
}

/// <summary>Firebase non configuré (développement, tests) : la notification est seulement journalisée.</summary>
public sealed class LoggingPushSender(ILogger<LoggingPushSender> logger) : IPushSender
{
    public Task<IReadOnlyList<string>> SendAsync(IReadOnlyList<string> tokens, PushMessage message, CancellationToken cancellationToken)
    {
        logger.LogInformation("Notification push non envoyée (Firebase non configuré) : « {Titre} » vers {Appareils} appareil(s)",
            message.Title, tokens.Count);
        return Task.FromResult<IReadOnlyList<string>>([]);
    }
}

public static class PushSetup
{
    /// <summary>Firebase si le compte de service est configuré, sinon journalisation seule.</summary>
    public static IPushSender CreateSender(IServiceProvider services)
    {
        var options = services.GetRequiredService<IOptions<FirebaseOptions>>().Value;
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(PushSetup));
        if (!options.IsConfigured)
        {
            logger.LogInformation("Firebase non configuré : notifications push journalisées seulement.");
            return ActivatorUtilities.CreateInstance<LoggingPushSender>(services);
        }

        try
        {
            return FirebasePushSender.Create(options);
        }
        catch (Exception ex)
        {
            // Fichier absent ou invalide : l'API démarre quand même, sans notifications.
            logger.LogError(ex, "Compte de service Firebase illisible : notifications push désactivées.");
            return ActivatorUtilities.CreateInstance<LoggingPushSender>(services);
        }
    }
}
