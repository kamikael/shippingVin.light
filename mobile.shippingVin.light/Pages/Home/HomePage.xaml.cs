using mobile.shippingVin.light.ViewModels.Home;

namespace mobile.shippingVin.light.Pages.Home;

public partial class HomePage : ContentPage
{
    private readonly HomeViewModel _viewModel;

    public HomePage(HomeViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Retour sur l'accueil (ex. après un changement de ville) : rechargé si besoin.</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.AppearCommand.ExecuteAsync(null);
    }
}
