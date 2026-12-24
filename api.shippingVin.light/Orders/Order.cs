using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Products;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

/// <summary>
/// Table d'association entre un client (<see cref="AppUser"/>) et un produit qu'il commande : une ligne par produit.
/// Les lignes d'un même panier partagent la même <see cref="Reference"/> (« BX-1048 ») et les mêmes informations de
/// commande (statut, paiement, livraison, frais), modifiées toujours ensemble par <see cref="OrderService"/>.
/// Le magasin est celui du produit. Prix, frais et commission sont copiés à la création.
/// </summary>
public class Order : BaseEntity
{
    public const int ReferenceMaxLength = 12;
    public const int LandmarkMaxLength = shared.shippingVin.light.Contracts.Orders.DeliveryLandmark.MaxLength;
    public const int PhoneMaxLength = 20;
    public const int ReasonMaxLength = OrderLimits.ReasonMaxLength;
    public const int ProductNameMaxLength = 150;

    /// <summary>Numéro de la commande, commun à toutes les lignes d'un même panier : « BX-1048 ».</summary>
    public string Reference { get; set; } = string.Empty;

    public Guid ClientId { get; set; }
    public AppUser Client { get; set; } = null!;

    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    /// <summary>Nom copié : la commande reste lisible si le produit change ou disparaît du catalogue.</summary>
    public string ProductName { get; set; } = string.Empty;

    /// <summary>Prix payé (promo comprise) au moment de la commande, FCFA.</summary>
    public decimal UnitPrice { get; set; }

    public int Quantity { get; set; }

    /// <summary>UnitPrice × Quantity (FCFA).</summary>
    public decimal Total { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Placed;

    public PaymentMethod PaymentMethod { get; set; }

    /// <summary>Frais de livraison de la commande (FCFA) : même valeur sur chaque ligne du panier, comptés une seule fois.</summary>
    public decimal DeliveryFee { get; set; }

    /// <summary>Taux de la plateforme copié à la création (%).</summary>
    public decimal CommissionPercent { get; set; }

    /// <summary>Commission sur le total de la ligne (FCFA, arrondie).</summary>
    public decimal CommissionAmount { get; set; }

    /// <summary>Position de livraison (null : client sans GPS, repère seul).</summary>
    public double? DeliveryLatitude { get; set; }

    public double? DeliveryLongitude { get; set; }

    public string? DeliveryLandmark { get; set; }

    public string DeliveryPhone { get; set; } = string.Empty;

    public string? RejectionReason { get; set; }

    // CreatedAt (BaseEntity) = date de la commande.
    public DateTime? StoreAcceptedAt { get; set; }
    public DateTime? DriverAcceptedAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? DeliveredAt { get; set; }

    /// <summary>
    /// Concurrence optimiste : deux changements simultanés (ex. le magasin accepte pendant que le client annule)
    /// → le second échoue (DbUpdateConcurrencyException → 409). PostgreSQL : colonne système xmin.
    /// </summary>
    public uint Version { get; set; }
}

public class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    /// <summary>Séquence PostgreSQL des références (BX-1001, BX-1002…).</summary>
    public const string ReferenceSequence = "order_reference_seq";
    public const long FirstReferenceNumber = 1001;

    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders", t =>
        {
            t.HasCheckConstraint("ck_orders_quantity_positive", "quantity > 0");
            t.HasCheckConstraint("ck_orders_amounts", "unit_price > 0 AND total > 0 AND delivery_fee >= 0 AND commission_amount >= 0");
            t.HasCheckConstraint("ck_orders_commission_percent", "commission_percent BETWEEN 0 AND 100");
        });

        builder.Property(o => o.Reference).HasMaxLength(Order.ReferenceMaxLength).IsRequired();
        builder.HasIndex(o => new { o.Reference, o.ProductId }).IsUnique(); // un produit une seule fois par commande

        builder.Property(o => o.ProductName).HasMaxLength(Order.ProductNameMaxLength).IsRequired();
        builder.Property(o => o.UnitPrice).HasPrecision(10, 0);
        builder.Property(o => o.Total).HasPrecision(10, 0);
        builder.Property(o => o.DeliveryFee).HasPrecision(10, 0);
        builder.Property(o => o.CommissionAmount).HasPrecision(10, 0);
        builder.Property(o => o.CommissionPercent).HasPrecision(5, 2);

        builder.Property(o => o.DeliveryLandmark).HasMaxLength(Order.LandmarkMaxLength);
        builder.Property(o => o.DeliveryPhone).HasMaxLength(Order.PhoneMaxLength).IsRequired();
        builder.Property(o => o.RejectionReason).HasMaxLength(Order.ReasonMaxLength);

        builder.Property(o => o.Version).IsRowVersion(); // PostgreSQL : xmin ; SQLite : voir SqliteAppDbContext

        builder.HasOne(o => o.Client).WithMany().HasForeignKey(o => o.ClientId);
        builder.HasOne(o => o.Product).WithMany().HasForeignKey(o => o.ProductId); // Restrict : produit commandé non supprimable

        builder.HasIndex(o => new { o.ClientId, o.CreatedAt }).IsDescending(false, true); // « Mes commandes »
        builder.HasIndex(o => new { o.Status, o.CreatedAt }); // expirations, tableau de bord
    }
}
