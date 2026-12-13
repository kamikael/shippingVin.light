using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Catalog;

/// <summary>Catégorie de produits réglée par l'admin. Une catégorie utilisée n'est jamais supprimée : on la désactive.</summary>
public class Category : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Groupe des filtres Vins / Bières / Champagnes (écran 06).</summary>
    public CategoryGroup Group { get; set; }

    public int DisplayOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

public class CategoryConfiguration : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("categories");
        builder.Property(c => c.Name).HasMaxLength(60).IsRequired();
        builder.HasIndex(c => c.Name).IsUnique();
        builder.HasIndex(c => new { c.IsActive, c.DisplayOrder });

        var seededAt = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        Category Seed(int n, string name, CategoryGroup group) => new()
        {
            Id = Guid.Parse($"0193b6a0-0000-7000-8000-0000000001{n:00}"),
            Name = name,
            Group = group,
            DisplayOrder = n,
            IsActive = true,
            CreatedAt = seededAt,
            UpdatedAt = seededAt
        };

        builder.HasData(
            Seed(1, "Vin rouge", CategoryGroup.Wine),
            Seed(2, "Vin blanc", CategoryGroup.Wine),
            Seed(3, "Vin rosé", CategoryGroup.Wine),
            Seed(4, "Champagne", CategoryGroup.Champagne),
            Seed(5, "Vin pétillant", CategoryGroup.Wine),
            Seed(6, "Bière", CategoryGroup.Beer),
            Seed(7, "Coffrets", CategoryGroup.Other));
    }
}
