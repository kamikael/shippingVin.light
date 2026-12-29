using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

/// <summary>
/// En-tête d'une commande (un panier, un magasin) : client, magasin, livreur, statut, paiement, frais, livraison.
/// Les produits commandés sont les <see cref="Lines"/> (composition : supprimées avec la commande).
/// Montants calculés et copiés à la création ; la commande reste lisible si le catalogue change.
/// </summary>
public class Order : BaseEntity
{
    public const int ReferenceMaxLength = 12;
    public const int LandmarkMaxLength = shared.shippingVin.light.Contracts.Orders.DeliveryLandmark.MaxLength;
    public const int PhoneMaxLength = 20;
    public const int ReasonMaxLength = OrderLimits.ReasonMaxLength;

    /// <summary>Numéro de la commande, unique : « BX-1048 ».</summary>
    public string Reference { get; set; } = string.Empty;

    public Guid ClientId { get; set; }
    public AppUser Client { get; set; } = null!;

    public Guid StoreId { get; set; }
    public Store Store { get; set; } = null!;


    public OrderStatus Status { get; set; } = OrderStatus.Placed;

    public PaymentMethod PaymentMethod { get; set; }

    /// <summary>Somme des lignes (FCFA).</summary>
    public decimal Subtotal { get; set; }

    /// <summary>Frais de livraison de la ville du magasin (FCFA).</summary>
    public decimal DeliveryFee { get; set; }

    /// <summary>Subtotal + DeliveryFee (FCFA) : montant à payer.</summary>
    public decimal Total { get; set; }

    /// <summary>Taux de la plateforme copié à la création (%).</summary>
    public decimal CommissionPercent { get; set; }

    /// <summary>Commission sur le sous-total (FCFA, arrondie ; pas sur les frais de livraison).</summary>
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

    /// <summary>« Commande prête » (marquée par le magasin) : base de la livraison estimée.</summary>
    public DateTime? ReadyAt { get; set; }

    public DateTime? DeliveredAt { get; set; }

    public List<OrderLine> Lines { get; set; } = [];

    /// <summary>Livraisons (classe d'association avec les livreurs) : au plus une en cours.</summary>
    public List<Delivery> Deliveries { get; set; } = [];

    /// <summary>Livraison en cours, sinon la dernière livrée ou échouée (null : aucun livreur n'a accepté, ou abandon).</summary>
    public Delivery? CurrentDelivery => Deliveries
        .Where(d => d.Status != shared.shippingVin.light.Enums.DeliveryStatus.Abandoned)
        .OrderByDescending(d => d.AcceptedAt)
        .FirstOrDefault();

    /// <summary>Livreur de la commande : celui de <see cref="CurrentDelivery"/> (Deliveries.Driver doit être chargé).</summary>
    public Drivers.Driver? Driver => CurrentDelivery?.Driver;

    /// <summary>Tentatives de paiement (Mobile Money), la plus récente en dernier.</summary>
    public List<Payments.Payment> Payments { get; set; } = [];

    /// <summary>Nombre de bouteilles / articles.</summary>
    public int ItemCount => Lines.Sum(l => l.Quantity);

    /// <summary>
    /// Concurrence optimiste : deux changements simultanés (ex. le magasin accepte pendant que le client annule)
    /// → le second échoue (DbUpdateConcurrencyException → 409). PostgreSQL : colonne système xmin.
    /// </summary>
    public uint Version { get; set; }
}

/// <summary>Un produit du panier : nom et prix copiés au moment de l'achat.</summary>
public class OrderLine : BaseEntity
{
    public const int ProductNameMaxLength = 150;

    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public Guid ProductId { get; set; }
    public Products.Product Product { get; set; } = null!;

    /// <summary>Nom copié : la commande reste lisible si le produit change ou disparaît du catalogue.</summary>
    public string ProductName { get; set; } = string.Empty;

    /// <summary>Prix payé (promo comprise) au moment de la commande, FCFA.</summary>
    public decimal UnitPrice { get; set; }

    public int Quantity { get; set; }

    /// <summary>UnitPrice × Quantity (FCFA).</summary>
    public decimal LineTotal { get; set; }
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
            t.HasCheckConstraint("ck_orders_amounts", "subtotal > 0 AND total > 0 AND delivery_fee >= 0 AND commission_amount >= 0");
            t.HasCheckConstraint("ck_orders_commission_percent", "commission_percent BETWEEN 0 AND 100");
        });

        builder.Property(o => o.Reference).HasMaxLength(Order.ReferenceMaxLength).IsRequired();
        builder.HasIndex(o => o.Reference).IsUnique();

        builder.Property(o => o.Subtotal).HasPrecision(10, 0);
        builder.Property(o => o.Total).HasPrecision(10, 0);
        builder.Property(o => o.DeliveryFee).HasPrecision(10, 0);
        builder.Property(o => o.CommissionAmount).HasPrecision(10, 0);
        builder.Property(o => o.CommissionPercent).HasPrecision(5, 2);

        builder.Property(o => o.DeliveryLandmark).HasMaxLength(Order.LandmarkMaxLength);
        builder.Property(o => o.DeliveryPhone).HasMaxLength(Order.PhoneMaxLength).IsRequired();
        builder.Property(o => o.RejectionReason).HasMaxLength(Order.ReasonMaxLength);

        builder.Property(o => o.Version).IsRowVersion(); // PostgreSQL : xmin ; SQLite : voir SqliteAppDbContext

        builder.HasOne(o => o.Client).WithMany().HasForeignKey(o => o.ClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(o => o.Store).WithMany().HasForeignKey(o => o.StoreId).OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(o => o.CurrentDelivery);
        builder.Ignore(o => o.Driver);
        builder.HasMany(o => o.Lines).WithOne(l => l.Order).HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Cascade); // composition

        builder.HasIndex(o => new { o.ClientId, o.CreatedAt }).IsDescending(false, true); // « Mes commandes »
        builder.HasIndex(o => new { o.StoreId, o.Status }); // commandes du magasin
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
            t.HasCheckConstraint("ck_order_lines_amounts", "unit_price > 0 AND line_total > 0");
        });

        builder.Property(l => l.ProductName).HasMaxLength(OrderLine.ProductNameMaxLength).IsRequired();
        builder.Property(l => l.UnitPrice).HasPrecision(10, 0);
        builder.Property(l => l.LineTotal).HasPrecision(10, 0);

        builder.HasOne(l => l.Product).WithMany().HasForeignKey(l => l.ProductId).OnDelete(DeleteBehavior.Restrict); // produit commandé non supprimable
        builder.HasIndex(l => new { l.OrderId, l.ProductId }).IsUnique(); // un produit une seule fois par commande
    }
}
