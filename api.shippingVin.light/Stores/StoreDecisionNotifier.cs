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
/// Pour l'instant : trace dans les logs. Les notifications push / SMS arrivent avec SHIP-64, qui remplacera
/// cette implémentation sans toucher au contrôleur.
/// </summary>
public interface IStoreDecisionNotifier
{
    Task NotifyAsync(Store store, StoreDecision decision, CancellationToken cancellationToken);
}

public sealed class LoggingStoreDecisionNotifier(ILogger<LoggingStoreDecisionNotifier> logger) : IStoreDecisionNotifier
{
    public Task NotifyAsync(Store store, StoreDecision decision, CancellationToken cancellationToken)
    {
        // Notification à envoyer avec SHIP-64 ; en attendant, l'événement métier suffit à tracer la décision.
        logger.StoreDecisionTaken(store.Id, store.Name, decision.ToString(), store.RejectionReason ?? "—");
        return Task.CompletedTask;
    }
}
