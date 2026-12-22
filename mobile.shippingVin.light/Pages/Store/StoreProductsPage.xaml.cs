using mobile.shippingVin.light.ViewModels.Store;

namespace mobile.shippingVin.light.Pages.Store;

public partial class StoreProductsPage : ContentPage
{
    private readonly StoreProductsViewModel _viewModel;

    public StoreProductsPage(StoreProductsViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    /// <summary>Recharge à chaque affichage : au retour du formulaire, le produit créé ou modifié apparaît.</summary>
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _ = _viewModel.LoadOfferSummaryAsync();
        await _viewModel.ReloadAsync(debounce: false);
    }
}
