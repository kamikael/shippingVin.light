using mobile.shippingVin.light.ViewModels.Addresses;

namespace mobile.shippingVin.light.Pages.Addresses;

public partial class AddressesPage : ContentPage
{
    private readonly AddressesViewModel _viewModel;

    public AddressesPage(AddressesViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Rechargée à chaque retour (après un ajout, une modification ou une suppression).</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadCommand.ExecuteAsync(null);
    }
}
