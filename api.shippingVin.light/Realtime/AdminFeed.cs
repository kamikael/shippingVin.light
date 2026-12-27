using Microsoft.AspNetCore.SignalR;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Drivers;

namespace api.shippingVin.light.Realtime;

/// <summary>Événements pour le back-office connecté (groupe admin) : la page A3 se met à jour sans recharger.</summary>
public interface IAdminFeed
{
    Task DriverChangedAsync(DriverChangedEvent change, CancellationToken cancellationToken);
}

public sealed class SignalRAdminFeed(IHubContext<OrdersHub> hub, ILogger<SignalRAdminFeed> logger) : IAdminFeed
{
    public async Task DriverChangedAsync(DriverChangedEvent change, CancellationToken cancellationToken)
    {
        try
        {
            await hub.Clients.Group(HubEvents.Groups.Admins).SendAsync(HubEvents.DriverChanged, change, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Diffusion temps réel impossible pour le livreur {LivreurId}", change.DriverId);
        }
    }
}
