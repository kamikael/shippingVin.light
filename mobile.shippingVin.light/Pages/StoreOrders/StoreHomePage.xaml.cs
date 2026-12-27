using mobile.shippingVin.light.ViewModels.StoreOrders;

namespace mobile.shippingVin.light.Pages.StoreOrders;

public partial class StoreHomePage : ContentPage
{
    private readonly StoreHomeViewModel _viewModel;

    public StoreHomePage(StoreHomeViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.AppearAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Disappear();
    }
}
