using mobile.shippingVin.light.ViewModels.Auth;

namespace mobile.shippingVin.light.Pages.Auth;

public partial class WelcomePage : ContentPage
{
    public WelcomePage(WelcomeViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }
}
