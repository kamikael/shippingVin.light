using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;

namespace api.shippingVin.light.Push;

/// <summary>
/// Envoie en tâche de fond les notifications de la file : retrouve les appareils du destinataire (gérant pour un magasin),
/// envoie à tous, supprime les jetons que Firebase refuse. Une erreur est journalisée, jamais propagée.
/// </summary>
public sealed class PushDispatcher(PushQueue queue, IServiceScopeFactory scopes, IPushSender sender, ILogger<PushDispatcher> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var request in queue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await DeliverAsync(request, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Notification push « {Titre} » non envoyée", request.Message.Title);
            }
        }
    }

    /// <summary>Un envoi (public pour les tests).</summary>
    public async Task DeliverAsync(PushRequest request, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var userId = request.UserId
            ?? await db.Stores.Where(s => s.Id == request.StoreId).Select(s => (Guid?)s.OwnerId).SingleOrDefaultAsync(cancellationToken);
        if (userId is null)
        {
            return;
        }

        var tokens = await db.Devices.AsNoTracking().Where(d => d.UserId == userId).Select(d => d.FcmToken).ToListAsync(cancellationToken);
        if (tokens.Count == 0)
        {
            return; // aucun téléphone connecté à ce compte
        }

        var invalid = await sender.SendAsync(tokens, request.Message, cancellationToken);
        if (invalid.Count > 0)
        {
            var removed = await db.Devices.Where(d => invalid.Contains(d.FcmToken)).ExecuteDeleteAsync(cancellationToken);
            logger.LogInformation("{Nombre} appareil(s) au jeton invalide supprimé(s)", removed);
        }
    }
}
