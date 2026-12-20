using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Products;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

/// <summary>
/// Commande d'un client dans un magasin. Montants, taux de commission et adresse sont copiés à la création :
/// une modification ultérieure du produit, de la ville ou des paramètres ne change pas une commande passée.
/// Le statut ne change que par <see cref="OrderService.TransitionAsync"/> (machine à états + historique).
/// </summary>
public class Order : BaseEntity
{
    public const int ReferenceMaxLength = 12;
    public const int LandmarkMaxLength = 250;
    public const int PhoneMaxLength = 20;
    public const int ReasonMaxLength = 300;

    /// <summary>Référence lisible, unique : « BX-1048 ».</summary>
    public string Reference { get; set; } = string.Empty;

    public Guid ClientId { get; set; }
    public AppUser Client { get; set; } = null!;

    public Guid StoreId { get; set; }
    public Store Store { get; set; } = null!;

    // DriverId : ajouté avec les livreurs (SHIP-56).

    public OrderStatus Status { get; set; } = OrderStatus.Placed;

    public PaymentMethod PaymentMethod { get; set; }

    /// <summary>FCFA.</summary>
    public decimal Subtotal { get; set; }

    /// <summary>Frais de livraison de la ville au moment de la commande (FCFA).</summary>
    public decimal DeliveryFee { get; set; }

    public decimal Total { get; set; }

    /// <summary>Taux de la plateforme copié à la création (%).</summary>
    public decimal CommissionPercent { get; set; }

    /// <summary>Commission sur le sous-total (FCFA, arrondie).</summary>
    public decimal CommissionAmount { get; set; }

    /// <summary>Position de l'épingle finale (null : client sans GPS, repère seul).</summary>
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
    /// Concurrence optimiste : deux transitions simultanées (ex. le magasin accepte pendant que le client annule)
    /// → la seconde échoue (DbUpdateConcurrencyException → 409). PostgreSQL : colonne système xmin.
    /// </summary>
    public uint Version { get; set; }

    public List<OrderLine> Lines { get; set; } = [];
    public List<OrderStatusChange> History { get; set; } = [];
}

/// <summary>Produit commandé. Nom et prix copiés : la commande reste lisible si le produit change ou disparaît du catalogue.</summary>
public class OrderLine : BaseEntity
{
    public Guid OrderId { get; set; }

    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public string ProductName { get; set; } = string.Empty;

    /// <summary>Prix payé (promo comprise) au moment de la commande, FCFA.</summary>
    public decimal UnitPrice { get; set; }

    public int Quantity { get; set; }

    public decimal LineTotal { get; set; }
}

/// <summary>Historique : une ligne par changement d'état (qui, quand, pourquoi).</summary>
public class OrderStatusChange : BaseEntity
{
    public Guid OrderId { get; set; }

    /// <summary>null : création de la commande.</summary>
    public OrderStatus? FromStatus { get; set; }

    public OrderStatus ToStatus { get; set; }

    /// <summary>null : action du système (expiration…).</summary>
    public Guid? ByUserId { get; set; }

    public string? Reason { get; set; }

    public DateTime At { get; set; }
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
            t.HasCheckConstraint("ck_orders_amounts_not_negative", "subtotal >= 0 AND delivery_fee >= 0 AND total >= 0 AND commission_amount >= 0");
            t.HasCheckConstraint("ck_orders_commission_percent", "commission_percent BETWEEN 0 AND 100");
        });

        builder.Property(o => o.Reference).HasMaxLength(Order.ReferenceMaxLength).IsRequired();
        builder.HasIndex(o => o.Reference).IsUnique();

        builder.Property(o => o.Subtotal).HasPrecision(10, 0);
        builder.Property(o => o.DeliveryFee).HasPrecision(10, 0);
        builder.Property(o => o.Total).HasPrecision(10, 0);
        builder.Property(o => o.CommissionAmount).HasPrecision(10, 0);
        builder.Property(o => o.CommissionPercent).HasPrecision(5, 2);

        builder.Property(o => o.DeliveryLandmark).HasMaxLength(Order.LandmarkMaxLength);
        builder.Property(o => o.DeliveryPhone).HasMaxLength(Order.PhoneMaxLength).IsRequired();
        builder.Property(o => o.RejectionReason).HasMaxLength(Order.ReasonMaxLength);

        builder.Property(o => o.Version).IsRowVersion(); // PostgreSQL : xmin ; SQLite : voir SqliteAppDbContext

        builder.HasOne(o => o.Client).WithMany().HasForeignKey(o => o.ClientId);
        builder.HasOne(o => o.Store).WithMany().HasForeignKey(o => o.StoreId);
        builder.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(o => o.History).WithOne().HasForeignKey(h => h.OrderId).OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => new { o.ClientId, o.CreatedAt }).IsDescending(false, true); // « Mes commandes »
        builder.HasIndex(o => new { o.StoreId, o.Status }); // commandes du magasin par statut
        builder.HasIndex(o => new { o.Status, o.CreatedAt }); // expirations, tableau de bord
    }
}

public class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> builder)
    {
        builder.ToTable("order_lines", t =>
        {
            t.HasCheckConstraint("ck_order_lines_quantity_positive", "quantity > 0");
            t.HasCheckConstraint("ck_order_lines_amounts_positive", "unit_price > 0 AND line_total > 0");
        });

        builder.Property(l => l.ProductName).HasMaxLength(150).IsRequired();
        builder.Property(l => l.UnitPrice).HasPrecision(10, 0);
        builder.Property(l => l.LineTotal).HasPrecision(10, 0);
        builder.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId); // Restrict : produit commandé non supprimable
    }
}

public class OrderStatusChangeConfiguration : IEntityTypeConfiguration<OrderStatusChange>
{
    public void Configure(EntityTypeBuilder<OrderStatusChange> builder)
    {
        builder.ToTable("order_status_history");
        builder.Property(h => h.Reason).HasMaxLength(Order.ReasonMaxLength);
        builder.HasOne<AppUser>().WithMany().HasForeignKey(h => h.ByUserId);
        builder.HasIndex(h => new { h.OrderId, h.At });
    }
}
