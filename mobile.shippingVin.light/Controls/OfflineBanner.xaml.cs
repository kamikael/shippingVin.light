using mobile.shippingVin.light.ViewModels;

namespace mobile.shippingVin.light.Controls;

public partial class OfflineBanner : ContentView
{
    public OfflineBanner()
    {
        InitializeComponent();
        BindingContext = IPlatformApplication.Current?.Services.GetService<ConnectivityBannerViewModel>();
    }
}
