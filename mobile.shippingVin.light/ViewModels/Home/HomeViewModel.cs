using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Auth;
using mobile.shippingVin.light.ViewModels.Auth;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Catalog;

namespace mobile.shippingVin.light.ViewModels.Home;

/// <summary>
/// Écran 05 Accueil : ville (appui → changer), recherche magasins + produits de la ville, carrousel des
/// « Offres de la semaine » créées par les magasins de la ville,
/// puces Tout / Vins / Bières / Champagnes, magasins de la ville (ouverts d'abord).
/// </summary>
public sealed partial class HomeViewModel(
    IStoresApi catalog,
    AuthSession session,
    Services.Catalog.BrowseCityState browseCity,
    TimeProvider time,
    ILogger<HomeViewModel> logger,
    IApiErrorPresenter errors) : ViewModelBase(errors)
{
    /// <summary>Magasins affichés sur l'accueil ; les autres via « Tout voir ».</summary>
    public const int HomeStoreCount = 10;

    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(350);

    /// <summary>Au-delà, les horaires affichés ont pu changer : on recharge en revenant sur l'accueil.</summary>
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(2);

    private readonly IApiErrorPresenter _errors = errors;
    private Guid? _cityId;
    private DateTimeOffset _loadedAt;
    private CancellationTokenSource? _searchCts;

    public ObservableCollection<GroupChip> Groups { get; } = [.. GroupChip.All()];

    public ObservableCollection<StoreCardItem> Stores { get; } = [];

    public ObservableCollection<StoreCardItem> SearchStores { get; } = [];

    public ObservableCollection<ProductResultItem> SearchProducts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StoresTitle))]
    public partial string CityName { get; set; } = "";

    public string StoresTitle => $"Magasins à {CityName}";

    /// <summary>Le client regarde une autre ville que sa ville par défaut (option « parcourir », rien n'est enregistré).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CityCaption))]
    public partial bool IsBrowsingOtherCity { get; set; }

    [ObservableProperty]
    public partial string DefaultCityName { get; set; } = "";

    /// <summary>« Votre ville » ou « Vous regardez » (autre ville que la ville par défaut).</summary>
    public string CityCaption => IsBrowsingOtherCity ? "Vous regardez" : "Votre ville";

    // ---------- Offres de la semaine (magasins de la ville) ----------
    public ObservableCollection<OfferCardItem> Offers { get; } = [];

    [ObservableProperty] public partial bool HasOffers { get; set; }

    // ---------- Magasins ----------
    [ObservableProperty] public partial bool HasMoreStores { get; set; }
    [ObservableProperty] public partial bool IsStoresEmpty { get; set; }
    [ObservableProperty] public partial bool IsRefreshing { get; set; }

    public string EmptyStoresText => Groups.FirstOrDefault(g => g.IsSelected)?.Group is null
        ? $"Pas encore de magasin partenaire à {CityName}. Revenez bientôt !"
        : $"Aucun magasin de {CityName} ne vend de {Groups.First(g => g.IsSelected).Label.ToLowerInvariant()} pour le moment.";

    // ---------- Recherche ----------
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearchMode), nameof(IsBrowseMode))]
    public partial string? SearchText { get; set; }

    [ObservableProperty] public partial bool IsSearching { get; set; }
    [ObservableProperty] public partial bool IsSearchEmpty { get; set; }
    [ObservableProperty] public partial bool HasSearchStores { get; set; }
    [ObservableProperty] public partial bool HasSearchProducts { get; set; }

    public bool IsSearchMode => (SearchText?.Trim().Length ?? 0) >= CatalogSearch.MinLength;

    public bool IsBrowseMode => !IsSearchMode;

    // ---------- Chargement ----------

    /// <summary>À chaque affichage : rechargé si la ville a changé (Profil) ou si les données datent.</summary>
    [RelayCommand]
    private async Task AppearAsync()
    {
        var user = await session.GetUserAsync();
        DefaultCityName = user?.CityName ?? "";
        IsBrowsingOtherCity = browseCity.CityId is { } browsed && browsed != user?.CityId;
        CityName = IsBrowsingOtherCity ? browseCity.CityName! : DefaultCityName;
        var cityId = IsBrowsingOtherCity ? browseCity.CityId : user?.CityId;
        var cityChanged = cityId != _cityId;
        _cityId = cityId;

        if (cityChanged || time.GetUtcNow() - _loadedAt > StaleAfter)
        {
            await LoadAsync();
            if (cityChanged && IsSearchMode)
            {
                await SearchNowAsync(SearchText!.Trim(), CancellationToken.None);
            }
        }
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            await LoadAsync();
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    private async Task LoadAsync()
    {
        if (_cityId is not { } cityId)
        {
            ErrorMessage = "Choisissez votre ville dans le Profil pour voir ses magasins.";
            return;
        }

        var group = Groups.First(g => g.IsSelected).Group;
        var offerTask = LoadOffersAsync(cityId);
        var page = await RunAsync(() => catalog.GetStoresAsync(cityId, group, page: 1, pageSize: HomeStoreCount));
        await offerTask;
        if (page is null)
        {
            return;
        }

        var now = time.GetUtcNow();
        Stores.Clear();
        foreach (var store in page.Items)
        {
            Stores.Add(new StoreCardItem(store, now));
        }

        HasMoreStores = page.TotalCount > Stores.Count;
        IsStoresEmpty = Stores.Count == 0;
        OnPropertyChanged(nameof(EmptyStoresText));
        _loadedAt = now;
    }

    /// <summary>Carrousel facultatif : une erreur le masque simplement, sans message.</summary>
    private async Task LoadOffersAsync(Guid cityId)
    {
        try
        {
            var offers = await catalog.GetOffersAsync(cityId);
            Offers.Clear();
            foreach (var offer in offers)
            {
                Offers.Add(new OfferCardItem(offer));
            }
        }
        catch (Exception ex) when (ApiErrors.Describe(ex) is not null || ApiErrors.IsCancellation(ex))
        {
            logger.LogDebug(ex, "Offres de la semaine non chargées.");
            Offers.Clear();
        }

        HasOffers = Offers.Count > 0;
    }

    // ---------- Actions ----------

    /// <summary>Regarder les magasins d'une autre ville, sans changer la ville par défaut.</summary>
    [RelayCommand]
    private static Task ChangeCityAsync() =>
        Shell.Current.GoToAsync($"{Routes.ChangeCity}?{CityViewModel.ChangeModeParameter}={CityViewModel.BrowseMode}");

    /// <summary>« Revenir à Douala » : retour à la ville par défaut.</summary>
    [RelayCommand]
    private Task BackToDefaultCityAsync()
    {
        browseCity.Clear();
        return AppearAsync();
    }

    [RelayCommand]
    private async Task SelectGroupAsync(GroupChip chip)
    {
        if (chip.IsSelected)
        {
            return;
        }

        foreach (var g in Groups)
        {
            g.IsSelected = g == chip;
        }

        await LoadAsync();
    }

    [RelayCommand]
    private Task SeeAllAsync() =>
        Shell.Current.GoToAsync(Routes.Stores, new ShellNavigationQueryParameters
        {
            [StoresViewModel.GroupParameter] = Groups.First(g => g.IsSelected).Group?.ToString() ?? "",
        });

    // Écran 06 (magasin) : pas encore construit.
    [RelayCommand]
    private static Task OpenStoreAsync(StoreCardItem store) =>
        Toast.Make($"La page de « {store.Name} » arrive bientôt.").Show();

    [RelayCommand]
    private static Task OpenOfferAsync(OfferCardItem offer) =>
        Toast.Make($"La page de « {offer.StoreName} » arrive bientôt.").Show();

    [RelayCommand]
    private static Task OpenProductAsync(ProductResultItem product) =>
        Shell.Current.GoToAsync($"{Routes.Product}?{Catalog.ProductViewModel.IdParameter}={product.Product.Id}");

    [RelayCommand]
    private void ClearSearch() => SearchText = null;

    // ---------- Recherche (attente de 350 ms entre deux frappes) ----------

    partial void OnSearchTextChanged(string? value)
    {
        _searchCts?.Cancel();
        _searchCts = null;
        var term = value?.Trim() ?? "";
        if (term.Length < CatalogSearch.MinLength)
        {
            SearchStores.Clear();
            SearchProducts.Clear();
            (IsSearching, IsSearchEmpty, HasSearchStores, HasSearchProducts) = (false, false, false, false);
            return;
        }

        var cts = _searchCts = new CancellationTokenSource();
        _ = DebouncedSearchAsync(term, cts.Token);
    }

    private async Task DebouncedSearchAsync(string term, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(SearchDelay, cancellationToken);
            await SearchNowAsync(term, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // frappe suivante
        }
    }

    private async Task SearchNowAsync(string term, CancellationToken cancellationToken)
    {
        if (_cityId is not { } cityId)
        {
            return;
        }

        IsSearching = true;
        try
        {
            var result = await catalog.SearchAsync(cityId, term, cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var now = time.GetUtcNow();
            SearchStores.Clear();
            foreach (var store in result.Stores)
            {
                SearchStores.Add(new StoreCardItem(store, now));
            }

            SearchProducts.Clear();
            foreach (var product in result.Products)
            {
                SearchProducts.Add(new ProductResultItem(product));
            }

            HasSearchStores = SearchStores.Count > 0;
            HasSearchProducts = SearchProducts.Count > 0;
            IsSearchEmpty = !HasSearchStores && !HasSearchProducts;
        }
        catch (Exception ex) when (ApiErrors.IsCancellation(ex))
        {
            // recherche remplacée par une plus récente
        }
        catch (Exception ex) when (ApiErrors.Describe(ex) is not null)
        {
            await _errors.ShowAsync(ex);
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                IsSearching = false;
            }
        }
    }
}
