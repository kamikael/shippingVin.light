using mobile.shippingVin.light.ViewModels.Home;

namespace mobile.shippingVin.light.Pages.Home;

public partial class StoresPage : ContentPage
{
    private readonly StoresViewModel _viewModel;

    public StoresPage(StoresViewModel viewModel)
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
