using mobile.shippingVin.light.ViewModels.Addresses;

namespace mobile.shippingVin.light.Pages.Addresses;

public partial class AddressFormPage : ContentPage
{
    private readonly AddressFormViewModel _viewModel;

    public AddressFormPage(AddressFormViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadCommand.ExecuteAsync(null);
    }
}
