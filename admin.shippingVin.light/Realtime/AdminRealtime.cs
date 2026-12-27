using admin.shippingVin.light.Api;
using admin.shippingVin.light.Auth;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Realtime;

namespace admin.shippingVin.light.Realtime;

/// <summary>
/// Temps réel du back-office (un par onglet ouvert) : <see cref="OrderHubClient"/> du projet shared, connecté avec le
/// jeton de l'admin. L'admin rejoint le groupe des administrateurs (alertes de paiement) et peut suivre une commande.
/// </summary>
public sealed class AdminRealtime(IOptions<ApiOptions> api, AdminAuthService auth, ILogger<OrderHubClient> logger) : IAsyncDisposable
{
    public OrderHubClient Client { get; } = new(api.Value.BaseUrl, () => auth.GetAccessTokenAsync(), logger);

    public ValueTask DisposeAsync() => Client.DisposeAsync();
}
