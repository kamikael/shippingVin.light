using mobile.shippingVin.light.ViewModels.Driver;

namespace mobile.shippingVin.light.Pages.Driver;

/// <summary>Page commune aux onglets « En cours » et « Historique » (le ViewModel décide de la liste).</summary>
public partial class DriverActivityPage : ContentPage
{
    private readonly DriverActivityViewModel _viewModel;

    protected DriverActivityPage(DriverActivityViewModel viewModel, string title, string emptyText)
    {
        InitializeComponent();
        Title = title;
        EmptyLabel.Text = emptyText;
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

/// <summary>Onglet « En cours ».</summary>
public sealed class DriverCurrentPage(DriverCurrentViewModel viewModel)
    : DriverActivityPage(viewModel, "En cours", "Acceptez une mission dans l'onglet Missions : elle s'affichera ici.");

/// <summary>Onglet « Historique » : livraisons du jour.</summary>
public sealed class DriverHistoryPage(DriverHistoryViewModel viewModel)
    : DriverActivityPage(viewModel, "Historique", "Vos livraisons du jour s'afficheront ici.");
