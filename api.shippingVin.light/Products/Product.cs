using api.shippingVin.light.Catalog;
using api.shippingVin.light.Data;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

using shared.shippingVin.light.Contracts.Products;

namespace api.shippingVin.light.Products;

/// <summary>Produit du catalogue d'un magasin. Visible des clients s'il est actif (et donc a au moins une photo).</summary>
public class Product : BaseEntity
{
    public const int MaxPhotos = 6;

    public Guid StoreId { get; set; }
    public Store Store { get; set; } = null!;

    public Guid CategoryId { get; set; }
    public Category Category { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>FCFA, sans décimales.</summary>
    public decimal Price { get; set; }

    /// <summary>FCFA, inférieur à <see cref="Price"/> ; null = pas de promo.</summary>
    public decimal? PromoPrice { get; set; }

    public int? VolumeCl { get; set; }
    public decimal? AlcoholDegree { get; set; }
    public int? Vintage { get; set; }
    public string? Country { get; set; }

    /// <summary>Région ou appellation (« Bordeaux »).</summary>
    public string? Region { get; set; }

    /// <summary>Marque ou domaine.</summary>
    public string? Brand { get; set; }

    /// <summary>Cépage(s) (« Merlot, Cabernet »).</summary>
    public string? Grapes { get; set; }

    /// <summary>Jamais négatif. À 0 : « Épuisé », visible mais non commandable.</summary>
    public int Stock { get; set; }

    public bool IsActive { get; set; }

    /// <summary>Triées par <see cref="ProductPhoto.SortOrder"/> ; la 1re est la photo principale.</summary>
    public List<ProductPhoto> Photos { get; set; } = [];
}

public class ProductPhoto : BaseEntity
{
    public Guid ProductId { get; set; }

    public string Url { get; set; } = string.Empty;

    /// <summary>0 = photo principale.</summary>
    public int SortOrder { get; set; }
}

public class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products", t =>
        {
            t.HasCheckConstraint("ck_products_price_positive", "price > 0");
            t.HasCheckConstraint("ck_products_promo_below_price", "promo_price IS NULL OR (promo_price > 0 AND promo_price < price)");
            t.HasCheckConstraint("ck_products_stock_not_negative", "stock >= 0");
        });

        builder.Property(p => p.Name).HasMaxLength(150).IsRequired();
        builder.Property(p => p.Description).HasColumnType("text");
        builder.Property(p => p.Price).HasPrecision(10, 0);
        builder.Property(p => p.PromoPrice).HasPrecision(10, 0);
        builder.Property(p => p.AlcoholDegree).HasPrecision(4, 1);
        builder.Property(p => p.Country).HasMaxLength(ProductText.CountryMaxLength);
        builder.Property(p => p.Region).HasMaxLength(ProductText.RegionMaxLength);
        builder.Property(p => p.Brand).HasMaxLength(ProductText.BrandMaxLength);
        builder.Property(p => p.Grapes).HasMaxLength(ProductText.GrapesMaxLength);

        builder.HasOne(p => p.Store).WithMany().HasForeignKey(p => p.StoreId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId); // Restrict : catégorie utilisée = non supprimable
        builder.HasMany(p => p.Photos).WithOne().HasForeignKey(ph => ph.ProductId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(p => new { p.StoreId, p.IsActive });
        builder.HasIndex(p => new { p.StoreId, p.CategoryId });

        // Recherche par nom : index trigramme sur f_unaccent(name), créé en SQL dans la migration AddCatalogueClient
        // (EF ne sait pas déclarer un index sur une expression). Voir ProductQueries.SearchByName.
    }
}

public class ProductPhotoConfiguration : IEntityTypeConfiguration<ProductPhoto>
{
    public void Configure(EntityTypeBuilder<ProductPhoto> builder)
    {
        builder.ToTable("product_photos");
        builder.Property(ph => ph.Url).HasMaxLength(500).IsRequired();
        builder.HasIndex(ph => new { ph.ProductId, ph.SortOrder });
    }
}
