namespace api.shippingVin.light.Orders;

/// <summary>
/// Une commande telle que le client la voit : toutes les lignes <see cref="Order"/> d'un même panier
/// (même <see cref="Order.Reference"/>). Les informations de commande sont identiques sur chaque ligne ;
/// les montants s'additionnent, les frais de livraison comptent une seule fois.
/// </summary>
public sealed class OrderGroup
{
    public OrderGroup(IReadOnlyList<Order> rows)
    {
        if (rows.Count == 0)
        {
            throw new ArgumentException("Une commande a au moins une ligne.", nameof(rows));
        }

        Rows = rows.OrderBy(r => r.ProductName).ThenBy(r => r.ProductId).ToList();
    }

    /// <summary>Lignes (une par produit), triées par nom de produit.</summary>
    public IReadOnlyList<Order> Rows { get; }

    private Order First => Rows[0];

    public string Reference => First.Reference;
    public Guid ClientId => First.ClientId;
    public shared.shippingVin.light.Enums.OrderStatus Status => First.Status;
    public shared.shippingVin.light.Enums.PaymentMethod PaymentMethod => First.PaymentMethod;

    /// <summary>Somme des lignes (FCFA).</summary>
    public decimal Subtotal => Rows.Sum(r => r.Total);

    public decimal DeliveryFee => First.DeliveryFee;
    public decimal Total => Subtotal + DeliveryFee;
    public decimal CommissionPercent => First.CommissionPercent;
    public decimal CommissionAmount => Rows.Sum(r => r.CommissionAmount);
    public int ItemCount => Rows.Sum(r => r.Quantity);

    public double? DeliveryLatitude => First.DeliveryLatitude;
    public double? DeliveryLongitude => First.DeliveryLongitude;
    public string? DeliveryLandmark => First.DeliveryLandmark;
    public string DeliveryPhone => First.DeliveryPhone;
    public string? RejectionReason => First.RejectionReason;
    public DateTime CreatedAt => First.CreatedAt;
    public DateTime? StoreAcceptedAt => First.StoreAcceptedAt;
    public DateTime? DriverAcceptedAt => First.DriverAcceptedAt;
    public DateTime? PaidAt => First.PaidAt;
    public DateTime? DeliveredAt => First.DeliveredAt;
}
