using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Contracts.Products;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Store;

/// <summary>Filtre « Tout / Vins / Bières / Champagnes ».</summary>
public sealed partial class GroupFilter(string label, CategoryGroup? group) : ObservableObject
{
    public string Label { get; } = label;
    public CategoryGroup? Group { get; } = group;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>MagProduits : catalogue du magasin connecté, avec stock +/- et visibilité modifiables dans la liste.</summary>
public sealed partial class StoreProductsViewModel(
    IStoreProductsApi products,
    IStoreOfferApi offers,
    IApiErrorPresenter errors) : ViewModelBase(errors)
{
    private const int PageSize = 20;
    private static readonly TimeSpan SearchDelay = TimeSpan.FromMilliseconds(350);

    private readonly IApiErrorPresenter _errors = errors;
    private CancellationTokenSource? _loadCts;
    private int _page;
    private int _total;

    public ObservableCollection<StoreProductItemViewModel> Products { get; } = [];

    public IReadOnlyList<GroupFilter> Filters { get; } =
    [
        new("Tout", null) { IsSelected = true },
        new("Vins", CategoryGroup.Wine),
        new("Bières", CategoryGroup.Beer),
        new("Champagnes", CategoryGroup.Champagne),
    ];

    [ObservableProperty]
    public partial string? SearchText { get; set; }

    [ObservableProperty]
    public partial bool IsRefreshing { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingMore { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial string CountText { get; set; } = "";

    public bool IsEmpty => !IsBusy && !HasError && Products.Count == 0;

    /// <summary>Raccourci vers « Offre de la semaine » : « En ligne · Jusqu'au 31 décembre » ou invitation à en créer une.</summary>
    [ObservableProperty]
    public partial string OfferSummary { get; set; } = "Mettez une promo en avant sur l'accueil des clients";

    [ObservableProperty]
    public partial bool IsOfferRunning { get; set; }

    /// <summary>Résumé facultatif : une erreur garde simplement le texte par défaut.</summary>
    public async Task LoadOfferSummaryAsync()
    {
        try
        {
            var mine = await offers.GetMyOfferAsync();
            IsOfferRunning = mine.IsRunning;
            OfferSummary = mine switch
            {
                { IsRunning: true, EndsOn: { } end } => $"En ligne · {mine.Title} · {StoreOfferRules.EndsText(end, mine.Today)}",
                { HasOffer: true, IsExpired: false, Status: OfferStatus.Pending } => "Demande en attente de validation",
                { HasOffer: true, IsExpired: false, Status: OfferStatus.Rejected } => "Offre refusée : voir le motif",
                _ => "Mettez une promo en avant sur l'accueil des clients",
            };
        }
        catch (Exception ex) when (ApiErrors.Describe(ex) is not null || ApiErrors.IsCancellation(ex))
        {
            // l'écran de l'offre affichera l'erreur s'il y en a une
        }
    }

    [RelayCommand]
    private static Task OpenOfferAsync() => Shell.Current.GoToAsync(Routes.StoreOffer);

    private CategoryGroup? SelectedGroup => Filters.First(f => f.IsSelected).Group;

    partial void OnSearchTextChanged(string? value) => _ = ReloadAsync(debounce: true);

    [RelayCommand]
    private Task SelectFilterAsync(GroupFilter filter)
    {
        if (filter.IsSelected)
        {
            return Task.CompletedTask;
        }

        foreach (var f in Filters)
        {
            f.IsSelected = f == filter;
        }

        return ReloadAsync(debounce: false);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        try
        {
            await ReloadAsync(debounce: false);
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        if (IsBusy || IsLoadingMore || Products.Count >= _total || _loadCts is null)
        {
            return;
        }

        IsLoadingMore = true;
        try
        {
            var token = _loadCts.Token;
            var next = await RunAsync(() => products.GetProductsAsync(Search, null, SelectedGroup, _page + 1, PageSize, token));
            if (next is not null && !token.IsCancellationRequested)
            {
                _page = next.Page;
                Append(next.Items);
            }
        }
        finally
        {
            IsLoadingMore = false;
        }
    }

    /// <summary>Recharge la 1re page (filtre, recherche, retour du formulaire). Annule le chargement précédent.</summary>
    public async Task ReloadAsync(bool debounce)
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();
        try
        {
            if (debounce)
            {
                await Task.Delay(SearchDelay, cts.Token);
            }

            var first = await RunAsync(() => products.GetProductsAsync(Search, null, SelectedGroup, 1, PageSize, cts.Token));
            if (cts.IsCancellationRequested)
            {
                return;
            }

            foreach (var item in Products)
            {
                item.ActiveToggled -= OnActiveToggled;
            }

            Products.Clear();
            if (first is not null)
            {
                _page = first.Page;
                _total = first.TotalCount;
                Append(first.Items);
                CountText = _total <= 1 ? $"{_total} produit" : $"{_total} produits";
            }

            OnPropertyChanged(nameof(IsEmpty));
        }
        catch (OperationCanceledException)
        {
            // Une saisie plus récente a relancé la recherche.
        }
    }

    private string? Search => string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim();

    private void Append(IEnumerable<StoreProductListItem> items)
    {
        foreach (var dto in items)
        {
            var item = new StoreProductItemViewModel(dto);
            item.ActiveToggled += OnActiveToggled;
            Products.Add(item);
        }
    }

    [RelayCommand]
    private Task IncreaseStockAsync(StoreProductItemViewModel item) => AdjustStockAsync(item, +1);

    [RelayCommand]
    private Task DecreaseStockAsync(StoreProductItemViewModel item) => AdjustStockAsync(item, -1);

    private async Task AdjustStockAsync(StoreProductItemViewModel item, int delta)
    {
        if (item.IsUpdating || item.Stock + delta < 0)
        {
            return;
        }

        // Affichage immédiat ; le serveur renvoie le stock réel (des ventes ont pu avoir lieu entre-temps).
        var previous = item.Stock;
        item.Stock = previous + delta;
        item.IsUpdating = true;
        try
        {
            var updated = await products.AdjustStockAsync(item.Id, new AdjustStockRequest(delta));
            item.Stock = updated.Stock;
        }
        catch (Exception ex)
        {
            item.Stock = previous;
            await _errors.ShowAsync(ex);
        }
        finally
        {
            item.IsUpdating = false;
        }
    }

    private async void OnActiveToggled(object? sender, bool isActive)
    {
        if (sender is not StoreProductItemViewModel item)
        {
            return;
        }

        item.IsUpdating = true;
        try
        {
            var updated = await products.SetActiveAsync(item.Id, new SetProductActiveRequest(isActive));
            item.SetActiveSilently(updated.IsActive);
        }
        catch (Exception ex)
        {
            // Ex. : produit sans photo, refusé par le serveur → l'interrupteur revient en arrière.
            item.SetActiveSilently(!isActive);
            await _errors.ShowAsync(ex);
        }
        finally
        {
            item.IsUpdating = false;
        }
    }

    [RelayCommand]
    private Task AddProductAsync() => Shell.Current.GoToAsync(Routes.StoreProductForm);

    [RelayCommand]
    private Task OpenProductAsync(StoreProductItemViewModel item) =>
        Shell.Current.GoToAsync($"{Routes.StoreProductForm}?id={item.Id}");
}
