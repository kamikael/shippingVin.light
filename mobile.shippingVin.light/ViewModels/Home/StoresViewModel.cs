using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Auth;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Home;

/// <summary>« Tout voir » depuis l'accueil : tous les magasins de la ville, par pages, avec les mêmes puces.</summary>
public sealed partial class StoresViewModel(
    IStoresApi catalog,
    AuthSession session,
    TimeProvider time,
    IApiErrorPresenter errors) : ViewModelBase(errors), IQueryAttributable
{
    public const string GroupParameter = "group";

    private const int PageSize = 20;

    private Guid? _cityId;
    private int _page;
    private int _total;
    private bool _loaded;

    public ObservableCollection<GroupChip> Groups { get; } = [.. GroupChip.All()];

    public ObservableCollection<StoreCardItem> Stores { get; } = [];

    [ObservableProperty] public partial string Title { get; set; } = "Magasins";
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial bool IsLoadingMore { get; set; }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue(GroupParameter, out var raw) && Enum.TryParse<CategoryGroup>(raw?.ToString(), out var group))
        {
            foreach (var chip in Groups)
            {
                chip.IsSelected = chip.Group == group;
            }
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_loaded)
        {
            return;
        }

        var user = await session.GetUserAsync();
        _cityId = user?.CityId;
        Title = user?.CityName is { } city ? $"Magasins à {city}" : "Magasins";
        _loaded = await ReloadAsync();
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

        await ReloadAsync();
    }

    /// <summary>Fin de liste atteinte : page suivante.</summary>
    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        if (IsBusy || IsLoadingMore || Stores.Count >= _total || _cityId is not { } cityId)
        {
            return;
        }

        IsLoadingMore = true;
        try
        {
            var group = Groups.First(g => g.IsSelected).Group;
            var page = await RunAsync(() => catalog.GetStoresAsync(cityId, group, _page + 1, PageSize));
            if (page is not null)
            {
                Append(page.Items, page.TotalCount);
                _page++;
            }
        }
        finally
        {
            IsLoadingMore = false;
        }
    }

    [RelayCommand]
    private static Task OpenStoreAsync(StoreCardItem store) =>
        Toast.Make($"La page de « {store.Name} » arrive bientôt.").Show();

    private async Task<bool> ReloadAsync()
    {
        if (_cityId is not { } cityId)
        {
            ErrorMessage = "Choisissez votre ville dans le Profil pour voir ses magasins.";
            return false;
        }

        var group = Groups.First(g => g.IsSelected).Group;
        var page = await RunAsync(() => catalog.GetStoresAsync(cityId, group, 1, PageSize));
        if (page is null)
        {
            return false;
        }

        Stores.Clear();
        _page = 1;
        Append(page.Items, page.TotalCount);
        IsEmpty = Stores.Count == 0;
        return true;
    }

    private void Append(IEnumerable<shared.shippingVin.light.Contracts.Stores.StoreSummaryResponse> items, int total)
    {
        var now = time.GetUtcNow();
        foreach (var store in items)
        {
            Stores.Add(new StoreCardItem(store, now));
        }

        _total = total;
    }
}
