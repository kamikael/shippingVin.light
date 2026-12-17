using mobile.shippingVin.light.ViewModels.Auth;

namespace mobile.shippingVin.light.Pages.Auth;

public partial class RegisterPage : ContentPage
{
    private readonly RegisterViewModel _viewModel;

    public RegisterPage(RegisterViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Le texte de la case est cliquable, comme un libellé de case à cocher.</summary>
    private void OnTermsTapped(object? sender, TappedEventArgs e) => _viewModel.AcceptTerms = !_viewModel.AcceptTerms;
}
