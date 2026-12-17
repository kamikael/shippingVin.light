using CommunityToolkit.Mvvm.ComponentModel;
using mobile.shippingVin.light.Services;
using shared.shippingVin.light.Contracts.Products;

namespace mobile.shippingVin.light.ViewModels.Store;

/// <summary>Ligne de la liste MagProduits : stock et visibilité modifiables sur place.</summary>
public sealed partial class StoreProductItemViewModel : ObservableObject
{
    /// <summary>Seuil du badge « faible » (maquette : « 2 · faible »).</summary>
    public const int LowStockThreshold = 3;

    private bool _syncingActive;

    public StoreProductItemViewModel(StoreProductListItem item)
    {
        Id = item.Id;
        Name = item.Name;
        Subtitle = item.VolumeCl is { } cl ? $"{item.CategoryName} · {cl} cl" : item.CategoryName;
        Photo = ApiImages.Source(item.MainPhotoUrl);
        HasPromo = item.PromoPrice is not null;
        PriceText = Formats.Fcfa(item.PromoPrice ?? item.Price);
        OldPriceText = item.PromoPrice is null ? null : Formats.Fcfa(item.Price);
        Stock = item.Stock;
        SetActiveSilently(item.IsActive);
    }

    public Guid Id { get; }
    public string Name { get; }
    public string Subtitle { get; }
    public ImageSource? Photo { get; }
    public bool HasPhoto => Photo is not null;
    public bool HasPromo { get; }
    public string PriceText { get; }
    public string? OldPriceText { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOutOfStock), nameof(IsLowStock), nameof(IsInStock), nameof(StockText), nameof(CanDecrease))]
    public partial int Stock { get; set; }

    /// <summary>Interrupteur « Visible » : le changement est envoyé par la liste (<see cref="ActiveToggled"/>).</summary>
    [ObservableProperty]
    public partial bool IsActive { get; set; }

    /// <summary>Un appel (stock ou visibilité) est en cours pour cette ligne.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDecrease), nameof(CanIncrease))]
    public partial bool IsUpdating { get; set; }

    public bool IsOutOfStock => Stock == 0;
    public bool IsLowStock => Stock is > 0 and <= LowStockThreshold;
    public bool IsInStock => Stock > LowStockThreshold;
    public string StockText => IsLowStock ? $"{Stock} · faible" : $"{Stock} en stock";
    public bool CanDecrease => !IsUpdating && Stock > 0;
    public bool CanIncrease => !IsUpdating;

    /// <summary>L'utilisateur a basculé l'interrupteur (pas une mise à jour venant du serveur).</summary>
    public event EventHandler<bool>? ActiveToggled;

    partial void OnIsActiveChanged(bool value)
    {
        if (!_syncingActive)
        {
            ActiveToggled?.Invoke(this, value);
        }
    }

    /// <summary>Met l'interrupteur à jour sans redéclencher d'appel (valeur du serveur ou retour arrière).</summary>
    public void SetActiveSilently(bool value)
    {
        _syncingActive = true;
        try
        {
            IsActive = value;
        }
        finally
        {
            _syncingActive = false;
        }
    }
}
