using mobile.shippingVin.light.ViewModels.Store;

namespace mobile.shippingVin.light.Pages.Store;

public partial class StoreProductFormPage : ContentPage
{
    private readonly StoreProductFormViewModel _viewModel;

    public StoreProductFormPage(StoreProductFormViewModel viewModel)
    {
        InitializeComponent();
        BindingContext = _viewModel = viewModel;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await _viewModel.LoadCommand.ExecuteAsync(null);
    }

    /// <summary>Glisser-déposer d'une photo : la 1re devient la principale.</summary>
    private void OnPhotosReordered(object? sender, EventArgs e) => _viewModel.PhotosChanged();

    /// <summary>Quitter pendant un envoi l'annule (les photos déjà envoyées restent sur le serveur, non rattachées).</summary>
    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (_viewModel.IsSaving)
        {
            _viewModel.CancelSaveCommand.Execute(null);
        }
    }
}
