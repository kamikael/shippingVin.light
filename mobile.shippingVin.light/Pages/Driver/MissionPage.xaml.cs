using mobile.shippingVin.light.ViewModels.Driver;

namespace mobile.shippingVin.light.Pages.Driver;

public partial class MissionPage : ContentPage
{
    private readonly MissionViewModel _viewModel;

    public MissionPage(MissionViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.AppearAsync(); // aussi au retour de l'écran Remise
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _viewModel.Disappear();
    }
}
