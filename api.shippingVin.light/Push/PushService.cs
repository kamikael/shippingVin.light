using System.Threading.Channels;

namespace api.shippingVin.light.Push;

/// <summary>Notification push : titre et texte en français, sans donnée sensible ; données pour ouvrir le bon écran.</summary>
public sealed record PushMessage(string Title, string Body, IReadOnlyDictionary<string, string> Data);

/// <summary>À qui envoyer : un utilisateur, ou le gérant d'un magasin (retrouvé au moment de l'envoi).</summary>
public sealed record PushRequest(Guid? UserId, Guid? StoreId, PushMessage Message)
{
    public static PushRequest ToUser(Guid userId, PushMessage message) => new(userId, null, message);

    public static PushRequest ToStore(Guid storeId, PushMessage message) => new(null, storeId, message);
}

/// <summary>
/// Notifications push (app fermée ou en arrière-plan) vers tous les appareils d'un utilisateur. L'envoi se fait en tâche de
/// fond (<see cref="PushDispatcher"/>) : l'appel ne bloque jamais la requête HTTP et une panne de Firebase ne la fait
/// jamais échouer.
/// </summary>
public interface IPushService
{
    ValueTask SendAsync(Guid userId, string title, string body, IReadOnlyDictionary<string, string>? data = null);

    /// <summary>Au gérant du magasin.</summary>
    ValueTask SendToStoreAsync(Guid storeId, string title, string body, IReadOnlyDictionary<string, string>? data = null);

    ValueTask SendAsync(PushRequest request);
}

/// <summary>File des notifications à envoyer (mémoire), lue par <see cref="PushDispatcher"/>.</summary>
public sealed class PushQueue
{
    private readonly Channel<PushRequest> _channel = Channel.CreateUnbounded<PushRequest>(new UnboundedChannelOptions { SingleReader = true });

    public ChannelReader<PushRequest> Reader => _channel.Reader;

    public ValueTask WriteAsync(PushRequest request) => _channel.Writer.WriteAsync(request);
}

public sealed class PushService(PushQueue queue) : IPushService
{
    private static readonly IReadOnlyDictionary<string, string> NoData = new Dictionary<string, string>();

    public ValueTask SendAsync(Guid userId, string title, string body, IReadOnlyDictionary<string, string>? data = null) =>
        queue.WriteAsync(PushRequest.ToUser(userId, new PushMessage(title, body, data ?? NoData)));

    public ValueTask SendToStoreAsync(Guid storeId, string title, string body, IReadOnlyDictionary<string, string>? data = null) =>
        queue.WriteAsync(PushRequest.ToStore(storeId, new PushMessage(title, body, data ?? NoData)));

    public ValueTask SendAsync(PushRequest request) => queue.WriteAsync(request);
}
