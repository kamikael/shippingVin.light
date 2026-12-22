using mobile.shippingVin.light.ViewModels.Catalog;

namespace mobile.shippingVin.light.Pages.Catalog;

public partial class ProductPage : ContentPage
{
    private readonly ProductViewModel _viewModel;

    public ProductPage(ProductViewModel viewModel)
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
