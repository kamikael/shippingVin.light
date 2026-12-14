using CommunityToolkit.Mvvm.ComponentModel;
using mobile.shippingVin.light.Services;

namespace mobile.shippingVin.light.ViewModels;

/// <summary>État du bandeau « Pas de connexion », partagé par toutes les pages.</summary>
public sealed partial class ConnectivityBannerViewModel : ObservableObject
{
    public ConnectivityBannerViewModel(IConnectivityService connectivity)
    {
        IsOffline = !connectivity.IsConnected;
        connectivity.ConnectivityChanged += (_, connected) => IsOffline = !connected;
    }

    [ObservableProperty]
    public partial bool IsOffline { get; set; }
}
