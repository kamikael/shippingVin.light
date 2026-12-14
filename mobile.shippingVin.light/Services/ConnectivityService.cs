namespace mobile.shippingVin.light.Services;

/// <summary>État du réseau de l'appareil (bandeau « Pas de connexion », appels API bloqués hors ligne).</summary>
public interface IConnectivityService
{
    bool IsConnected { get; }

    /// <summary>Levé (sur le thread principal) quand l'appareil perd ou retrouve le réseau.</summary>
    event EventHandler<bool>? ConnectivityChanged;
}

public sealed class ConnectivityService : IConnectivityService, IDisposable
{
    private readonly IConnectivity _connectivity;

    public ConnectivityService(IConnectivity connectivity)
    {
        _connectivity = connectivity;
        _connectivity.ConnectivityChanged += OnConnectivityChanged;
    }

    /// <summary>« Internet » ou accès limité (portail captif) comptent comme connectés : l'API dira le reste.</summary>
    public bool IsConnected => _connectivity.NetworkAccess is NetworkAccess.Internet or NetworkAccess.ConstrainedInternet;

    public event EventHandler<bool>? ConnectivityChanged;

    private void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() => ConnectivityChanged?.Invoke(this, IsConnected));

    public void Dispose() => _connectivity.ConnectivityChanged -= OnConnectivityChanged;
}
