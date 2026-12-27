using mobile.shippingVin.light.ViewModels.Orders;

namespace mobile.shippingVin.light.Pages.Orders;

public partial class OrderTrackingPage : ContentPage
{
    private readonly OrderTrackingViewModel _viewModel;

    public OrderTrackingPage(OrderTrackingViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.StartAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Stop();
    }
}
