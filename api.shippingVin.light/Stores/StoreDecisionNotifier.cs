using api.shippingVin.light.Observability;

namespace api.shippingVin.light.Stores;

public enum StoreDecision
{
    Approved,
    Rejected,
    Suspended,
    Reactivated,
}

/// <summary>
/// Prévient le magasin d'une décision de l'admin (validation, refus avec motif, suspension, réactivation).
/// Validation et refus : notification push au gérant (SHIP-64) ; toutes les décisions sont tracées dans les logs.
/// </summary>
public interface IStoreDecisionNotifier
{
    Task NotifyAsync(Store store, StoreDecision decision, CancellationToken cancellationToken);
}

/// <summary>Trace la décision (événement métier) et prévient le gérant par notification push (validé ou refusé).</summary>
public sealed class PushStoreDecisionNotifier(Push.IPushService push, ILogger<PushStoreDecisionNotifier> logger) : IStoreDecisionNotifier
{
    public async Task NotifyAsync(Store store, StoreDecision decision, CancellationToken cancellationToken)
    {
        logger.StoreDecisionTaken(store.Id, store.Name, decision.ToString(), store.RejectionReason ?? "—");
        var message = Push.AccountPushes.ForStore(decision);
        if (message is not null)
        {
            await push.SendAsync(store.OwnerId, message.Title, message.Body, message.Data);
        }
    }
}
