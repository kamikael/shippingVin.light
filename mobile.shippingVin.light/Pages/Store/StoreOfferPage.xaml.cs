using mobile.shippingVin.light.ViewModels.Store;

namespace mobile.shippingVin.light.Pages.Store;

public partial class StoreOfferPage : ContentPage
{
    private readonly StoreOfferViewModel _viewModel;

    public StoreOfferPage(StoreOfferViewModel viewModel)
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
