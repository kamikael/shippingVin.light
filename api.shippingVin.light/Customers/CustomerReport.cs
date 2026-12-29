using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Customers;

/// <summary>
/// Signalement sur un client (page A5 « Clients ») : créé automatiquement quand un livreur échoue pour âge (âge non prouvé,
/// client mineur). Le livreur qui signale se retrouve par la commande (sa livraison échouée).
/// </summary>
public class CustomerReport : BaseEntity
{
    public const int CommentMaxLength = 500;

    public Guid ClientId { get; set; }
    public AppUser Client { get; set; } = null!;

    public Guid? OrderId { get; set; }
    public Order? Order { get; set; }

    public CustomerReportType Type { get; set; }

    public string? Comment { get; set; }

    /// <summary>Traité par l'admin.</summary>
    public bool IsHandled { get; set; }
}

public class CustomerReportConfiguration : IEntityTypeConfiguration<CustomerReport>
{
    public void Configure(EntityTypeBuilder<CustomerReport> builder)
    {
        builder.ToTable("customer_reports");
        builder.Property(r => r.Comment).HasMaxLength(CustomerReport.CommentMaxLength);
        builder.HasIndex(r => r.ClientId);
        builder.HasOne(r => r.Client).WithMany().HasForeignKey(r => r.ClientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(r => r.Order).WithMany().HasForeignKey(r => r.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}
