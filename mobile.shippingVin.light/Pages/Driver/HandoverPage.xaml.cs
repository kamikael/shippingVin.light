using mobile.shippingVin.light.ViewModels.Driver;

namespace mobile.shippingVin.light.Pages.Driver;

public partial class HandoverPage : ContentPage
{
    private readonly HandoverViewModel _viewModel;
    private bool _loaded;

    public HandoverPage(HandoverViewModel viewModel)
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
            await _viewModel.LoadAsync();
        }
    }
}
