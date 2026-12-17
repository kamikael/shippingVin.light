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
        logger.LogInformation(
            "Décision magasin {StoreId} ({StoreName}) : {Decision}. Motif : {Reason}. Notification à envoyer (SHIP-64).",
            store.Id, store.Name, decision, store.RejectionReason ?? "—");
        return Task.CompletedTask;
    }
}
