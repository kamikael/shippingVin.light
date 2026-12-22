using CommunityToolkit.Mvvm.ComponentModel;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Home;

/// <summary>Carte magasin (écran 05) : photo, logo, nom, badge d'ouverture, adresse.</summary>
public sealed class StoreCardItem(StoreSummaryResponse store, DateTimeOffset now)
{
    public StoreSummaryResponse Store { get; } = store;

    public string Name => Store.Name;

    public string Address => Store.Address;

    public ImageSource? Photo { get; } = ApiImages.Source(store.FacadePhotoUrl);

    public ImageSource? Logo { get; } = ApiImages.Source(store.LogoUrl);

    public bool HasPhoto => Photo is not null;

    public bool HasLogo => Logo is not null;

    /// <summary>Sans logo : initiales du magasin dans la pastille.</summary>
    public string Initials => ProfileViewModel.InitialsOf(Store.Name);

    public bool IsOpen => Store.OpenStatus.IsOpenNow;

    /// <summary>« Ouvert · ferme à 22 h » / « Fermé · ouvre à 9 h », à l'heure de la ville.</summary>
    public string StatusText { get; } = StoreOpenStatusText.Format(store.OpenStatus, now);
}

/// <summary>Produit trouvé par la recherche de l'accueil.</summary>
public sealed class ProductResultItem(ProductSearchResult product)
{
    public ProductSearchResult Product { get; } = product;

    public string Name => Product.Name;

    public string StoreName => Product.StoreName;

    public ImageSource? Photo { get; } = ApiImages.Source(product.MainPhotoUrl);

    public bool HasPhoto => Photo is not null;

    public string PriceText => Formats.Fcfa(Product.PromoPrice ?? Product.Price);

    /// <summary>Prix barré quand le produit est en promotion.</summary>
    public string? OldPriceText => Product.PromoPrice is null ? null : Formats.Fcfa(Product.Price);

    public bool IsPromo => Product.PromoPrice is not null;

    public bool IsOutOfStock => Product.IsOutOfStock;
}

/// <summary>Puce de filtre : Tout / Vins / Bières / Champagnes.</summary>
public sealed partial class GroupChip(string label, CategoryGroup? group) : ObservableObject
{
    public string Label { get; } = label;

    public CategoryGroup? Group { get; } = group;

    [ObservableProperty] public partial bool IsSelected { get; set; }

    public static GroupChip[] All() =>
    [
        new("Tout", null) { IsSelected = true },
        new("Vins", CategoryGroup.Wine),
        new("Bières", CategoryGroup.Beer),
        new("Champagnes", CategoryGroup.Champagne),
    ];
}

/// <summary>Carte du carrousel « Offres de la semaine » : offre d'un magasin de la ville.</summary>
public sealed class OfferCardItem(StoreOfferCard offer)
{
    public Guid StoreId { get; } = offer.StoreId;
    public string StoreName { get; } = offer.StoreName;
    public string Title { get; } = offer.Title;
    public string? Details { get; } = offer.Details;
    public bool HasDetails => !string.IsNullOrEmpty(Details);

    /// <summary>« Cave du Plateau · Jusqu'au 31 décembre ».</summary>
    public string Footer { get; } = $"{offer.StoreName} · {offer.EndsText}";

    public string Description => $"Offre de {StoreName} : {Title}. {Details} {offer.EndsText}.";
}
