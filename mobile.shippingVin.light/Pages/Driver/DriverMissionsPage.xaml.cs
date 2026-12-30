using mobile.shippingVin.light.ViewModels.Driver;

namespace mobile.shippingVin.light.Pages.Driver;

public partial class DriverMissionsPage : ContentPage
{
    private readonly DriverMissionsViewModel _viewModel;

    public DriverMissionsPage(DriverMissionsViewModel viewModel)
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
