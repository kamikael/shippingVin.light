using System.Net.Http.Headers;
using admin.shippingVin.light.Auth;

namespace admin.shippingVin.light.Api;

/// <summary>Ajoute « Authorization: Bearer … » à chaque appel ; le jeton est rafraîchi avant expiration si besoin.</summary>
public sealed class AuthTokenHandler(AdminAuthService auth) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await auth.GetAccessTokenAsync(cancellationToken);
        request.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, cancellationToken);
    }
}
