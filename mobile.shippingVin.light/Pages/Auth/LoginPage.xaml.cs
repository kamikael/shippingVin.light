using mobile.shippingVin.light.ViewModels.Auth;

namespace mobile.shippingVin.light.Pages.Auth;

public partial class LoginPage : ContentPage
{
    public LoginPage(LoginViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = viewModel;
    }

    private void OnIdentifierCompleted(object? sender, EventArgs e) => PasswordEntry.Focus();
}
