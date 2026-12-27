using mobile.shippingVin.light.ViewModels.Orders;

namespace mobile.shippingVin.light.Pages.Orders;

public partial class PaymentPage : ContentPage
{
    private readonly PaymentViewModel _viewModel;

    public PaymentPage(PaymentViewModel viewModel)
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
