using mobile.shippingVin.light.ViewModels.StoreOrders;

namespace mobile.shippingVin.light.Pages.StoreOrders;

public partial class StoreOrdersPage : ContentPage
{
    private readonly StoreOrdersViewModel _viewModel;

    public StoreOrdersPage(StoreOrdersViewModel viewModel)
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
