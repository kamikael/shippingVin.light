using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Admin;

namespace admin.shippingVin.light.Services;

/// <summary>
/// Compteurs « à valider » des pastilles de la barre latérale. Rechargés à l'ouverture, à chaque navigation,
/// toutes les minutes, et par les pages après une validation (RefreshAsync).
/// </summary>
public sealed class PendingCountsState(IAdminApi adminApi, ILogger<PendingCountsState> logger)
{
    public PendingCountsResponse? Counts { get; private set; }

    public event Action? Changed;

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            Counts = await adminApi.GetPendingCountsAsync(cancellationToken);
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            // Pastilles secondaires : une erreur ici ne doit jamais déranger l'admin ni faire tomber la page.
            if (!ApiErrors.IsCancellation(ex))
            {
                logger.LogWarning(ex, "Compteurs à valider indisponibles.");
            }
        }
    }
}
