using shared.shippingVin.light.Api;

namespace mobile.shippingVin.light.Services.Api;

/// <summary>Sans réseau, l'appel échoue tout de suite avec un message clair (au lieu d'attendre l'expiration).</summary>
public sealed class ConnectivityHandler(IConnectivityService connectivity) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        connectivity.IsConnected
            ? base.SendAsync(request, cancellationToken)
            : Task.FromException<HttpResponseMessage>(new NoConnectionException());
}
