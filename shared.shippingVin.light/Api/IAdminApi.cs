using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Admin;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit des données générales du back office (rôle Admin).</summary>
[Headers("Authorization: Bearer")]
public interface IAdminApi
{
    /// <summary>Comptes à valider (pastilles « Magasins » et « Livreurs » de la barre latérale).</summary>
    [Get("/" + ApiRoutes.Admin.PendingCounts)]
    Task<PendingCountsResponse> GetPendingCountsAsync(CancellationToken cancellationToken = default);
}
