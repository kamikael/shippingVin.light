using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Cart;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Cart;
using shared.shippingVin.light.Contracts.Products;

namespace mobile.shippingVin.light.ViewModels.Catalog;

/// <summary>Ligne du tableau de la fiche (« Marque », « Cépage »…). Les lignes vides ne sont pas créées.</summary>
public sealed record ProductFact(string Label, string Value);

/// <summary>
/// Écran 07 « Fiche produit » : photos dans l'ordre du magasin, catégorie, nom, région · pays · contenance · degré,
/// prix, stock, magasin, description, tableau (marque, cépage, millésime), quantité de 1 au stock encore disponible
/// et « Ajouter · 18 500 F ». Une commande = un magasin : un produit d'un autre magasin propose de vider le panier.
/// </summary>
public sealed partial class ProductViewModel(IStoresApi catalog, CartService cart, IApiErrorPresenter errors)
    : ViewModelBase(errors), IQueryAttributable
{
    public const string IdParameter = "id";

    private ProductDetailResponse? _product;
    private Guid _productId;

    public ObservableCollection<ImageSource> Photos { get; } = [];

    public ObservableCollection<ProductFact> Facts { get; } = [];

    [ObservableProperty] public partial bool IsLoaded { get; set; }

    // ---------- En-tête ----------
    [ObservableProperty] public partial string Eyebrow { get; set; } = "";
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string? MetaLine { get; set; }
    [ObservableProperty] public partial string PriceText { get; set; } = "";
    [ObservableProperty] public partial string? OldPriceText { get; set; }
    [ObservableProperty] public partial string StockText { get; set; } = "";
    [ObservableProperty] public partial bool IsInStock { get; set; }
    [ObservableProperty] public partial string SoldByText { get; set; } = "";
    [ObservableProperty] public partial string? Description { get; set; }

    // ---------- Photos ----------
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CounterText))]
    public partial int PhotoPosition { get; set; }

    [ObservableProperty] public partial bool HasPhotos { get; set; }
    [ObservableProperty] public partial bool HasManyPhotos { get; set; }

    /// <summary>« 1 / 3 ».</summary>
    public string CounterText => $"{PhotoPosition + 1} / {Photos.Count}";

    // ---------- Quantité et ajout ----------
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddText))]
    [NotifyCanExecuteChangedFor(nameof(DecreaseCommand), nameof(IncreaseCommand))]
    public partial int Quantity { get; set; } = 1;

    /// <summary>Ce qu'on peut encore ajouter : stock moins la quantité déjà dans le panier.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddText), nameof(CanAdd))]
    [NotifyCanExecuteChangedFor(nameof(DecreaseCommand), nameof(IncreaseCommand), nameof(AddCommand))]
    public partial int MaxQuantity { get; set; }

    /// <summary>Sous le bouton : « Déjà 2 dans votre panier », ou pourquoi on ne peut pas commander.</summary>
    [ObservableProperty] public partial string? CartHint { get; set; }

    public bool CanAdd => _product is { IsOrderable: true } && MaxQuantity > 0;

    public string AddText => _product switch
    {
        null => "Ajouter",
        { IsOutOfStock: true } => "Épuisé",
        { IsStoreOpen: false } => "Magasin fermé",
        _ when MaxQuantity == 0 => "Tout le stock est dans votre panier",
        _ => $"Ajouter · {Formats.Fcfa(UnitPrice * Quantity)}",
    };

    private decimal UnitPrice => _product is null ? 0 : _product.PromoPrice ?? _product.Price;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue(IdParameter, out var value) && Guid.TryParse(value?.ToString(), out var id))
        {
            _productId = id;
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_productId == Guid.Empty || IsLoaded)
        {
            // Retour sur la fiche (ex. depuis le panier) : la quantité possible a pu changer.
            RefreshCartLimits();
            return;
        }

        var product = await RunAsync(() => catalog.GetProductAsync(_productId));
        if (product is null)
        {
            return;
        }

        Show(product);
        IsLoaded = true;
    }

    private void Show(ProductDetailResponse p)
    {
        _product = p;

        Photos.Clear();
        foreach (var url in p.PhotoUrls)
        {
            if (ApiImages.Source(url) is { } source)
            {
                Photos.Add(source);
            }
        }

        HasPhotos = Photos.Count > 0;
        HasManyPhotos = Photos.Count > 1;
        PhotoPosition = 0;
        OnPropertyChanged(nameof(CounterText));

        Eyebrow = p.CategoryName;
        Name = p.Name;
        MetaLine = Join(
            p.Region,
            p.Country,
            p.VolumeCl is { } cl ? $"{cl} cl" : null,
            p.AlcoholDegree is { } degree ? $"{Formats.Degree(degree)} % vol." : null);
        PriceText = $"{Formats.Thousands(UnitPrice)} FCFA";
        OldPriceText = p.PromoPrice is null ? null : Formats.Fcfa(p.Price);
        IsInStock = !p.IsOutOfStock;
        StockText = p.IsOutOfStock ? "Épuisé" : $"En stock · {p.Stock}";
        SoldByText = $"Vendu par {p.StoreName}";
        Description = string.IsNullOrWhiteSpace(p.Description) ? null : p.Description.Trim();

        Facts.Clear();
        AddFact("Marque", p.Brand);
        AddFact("Cépage", p.Grapes);
        AddFact("Millésime", p.Vintage?.ToString());

        RefreshCartLimits();
        OnPropertyChanged(nameof(AddText));
    }

    private void AddFact(string label, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            Facts.Add(new ProductFact(label, value.Trim()));
        }
    }

    /// <summary>Quantité maximale et message, d'après le stock et ce qui est déjà dans le panier.</summary>
    private void RefreshCartLimits()
    {
        if (_product is not { } p)
        {
            return;
        }

        var inCart = cart.QuantityOf(p.Id);
        MaxQuantity = p.IsOutOfStock ? 0 : Math.Max(0, p.Stock - inCart);
        Quantity = Math.Clamp(Quantity, 1, Math.Max(1, MaxQuantity));
        CartHint = p switch
        {
            { IsOutOfStock: true } => "Ce produit n'est plus disponible pour le moment.",
            { IsStoreOpen: false } => $"{p.StoreName} est fermé en ce moment : revenez pendant ses heures d'ouverture.",
            _ when inCart > 0 => $"Déjà {inCart} dans votre panier.",
            _ => null,
        };
        OnPropertyChanged(nameof(AddText));
    }

    private bool CanDecrease() => Quantity > 1;

    private bool CanIncrease() => Quantity < MaxQuantity;

    [RelayCommand(CanExecute = nameof(CanDecrease))]
    private void Decrease() => Quantity--;

    [RelayCommand(CanExecute = nameof(CanIncrease))]
    private void Increase() => Quantity++;

    [RelayCommand]
    private void PreviousPhoto() => PhotoPosition = PhotoPosition > 0 ? PhotoPosition - 1 : Photos.Count - 1;

    [RelayCommand]
    private void NextPhoto() => PhotoPosition = Photos.Count == 0 ? 0 : (PhotoPosition + 1) % Photos.Count;

    // Écran 06 (magasin) : pas encore construit.
    [RelayCommand]
    private Task OpenStoreAsync() =>
        _product is null ? Task.CompletedTask : Toast.Make($"La page de « {_product.StoreName} » arrive bientôt.").Show();

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private async Task AddAsync()
    {
        if (_product is not { } p)
        {
            return;
        }

        var item = new CartProduct(p.Id, p.StoreId, p.StoreName, p.Name, p.PhotoUrls.FirstOrDefault(), UnitPrice, p.Stock, p.VolumeCl);
        var result = cart.Add(item, Quantity);

        if (result.Status == CartAddStatus.OtherStore)
        {
            var replace = await Shell.Current.DisplayAlertAsync(
                "Commencer un nouveau panier ?",
                $"Votre panier contient des produits de {cart.StoreName}. Une commande se passe auprès d'un seul magasin. "
                + $"Vider le panier et ajouter « {p.Name} » ?",
                "Vider et ajouter",
                "Annuler");
            if (!replace)
            {
                return;
            }

            result = cart.StartNewWith(item, Quantity);
        }

        var message = result.Status switch
        {
            CartAddStatus.Added => $"Ajouté au panier : {result.QuantityAdded} × {p.Name}.",
            CartAddStatus.LimitedByStock =>
                $"Il ne restait que {result.QuantityAdded} en stock : vous en avez maintenant {result.QuantityInCart} dans le panier.",
            _ => "Vous avez déjà tout le stock disponible dans votre panier.",
        };

        Quantity = 1;
        RefreshCartLimits();
        await Toast.Make(message).Show();
    }

    private static string? Join(params string?[] parts)
    {
        var text = string.Join(" · ", parts.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!.Trim()));
        return text.Length == 0 ? null : text;
    }
}
