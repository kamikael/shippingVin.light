namespace api.shippingVin.light.Orders;

/// <summary>
/// Toutes les minutes : fait expirer les commandes sans réponse du magasin ou sans livreur, et annule celles
/// non payées 15 minutes après l'accord du livreur (<see cref="OrderService.ExpireDueAsync"/>).
/// </summary>
public sealed class OrderExpirationWorker(IServiceScopeFactory scopes, ILogger<OrderExpirationWorker> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<OrderService>().ExpireDueAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Expiration des commandes : échec, nouvel essai dans une minute.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
