using mobile.shippingVin.light.ViewModels.Auth;

namespace mobile.shippingVin.light.Pages.Auth;

public partial class CityPage : ContentPage
{
    private readonly CityViewModel _viewModel;
    private bool _loaded;

    public CityPage(CityViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!_loaded)
        {
            _loaded = true;
            await _viewModel.LoadCommand.ExecuteAsync(null);
        }
    }
}
