using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

/// <summary>Qui consulte le reçu : son compte et ses rôles.</summary>
public sealed record ReceiptViewer(Guid UserId, bool IsAdmin, bool IsStore, bool IsClient);

/// <summary>
/// Reçu d'une commande payée ou livrée (écran 11c). Visible par le client de la commande, son magasin et les
/// administrateurs ; pour tout autre compte la commande n'existe pas (404).
/// </summary>
public static class OrderReceipts
{
    public static async Task<OrderReceiptResponse> LoadAsync(AppDbContext db, string reference, ReceiptViewer viewer, CancellationToken cancellationToken)
    {
        var order = await db.Orders.AsNoTracking()
            .Include(o => o.Lines)
            .Include(o => o.Store)
            .Include(o => o.Payments)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.Reference == reference, cancellationToken);

        var visible = order is not null
            && (viewer.IsAdmin
                || (viewer.IsClient && order.ClientId == viewer.UserId)
                || (viewer.IsStore && order.Store.OwnerId == viewer.UserId));
        if (!visible)
        {
            throw ApiException.NotFound("Commande introuvable.", "order_not_found");
        }

        // Payée (Mobile Money confirmé) ou livrée (paiement à la livraison encaissé à la remise).
        if (order!.PaidAt is not { } paidAt)
        {
            throw ApiException.Conflict("Le reçu sera disponible une fois la commande payée.", "receipt_not_available");
        }

        return order.ToReceipt(paidAt);
    }

    public static OrderReceiptResponse ToReceipt(this Order order, DateTime paidAt) => new(
        order.Reference,
        order.CreatedAt,
        order.Store.Name,
        order.Store.Address,
        order.Lines.OrderBy(l => l.ProductName).ThenBy(l => l.ProductId)
            .Select(l => new OrderLineResponse(l.ProductId, l.ProductName, l.UnitPrice, l.Quantity, l.LineTotal)).ToList(),
        order.Subtotal,
        order.DeliveryFee,
        order.Total,
        order.PaymentMethod,
        paidAt,
        order.Payments
            .Where(p => p.Status == PaymentStatus.Paid)
            .OrderByDescending(p => p.ConfirmedAt)
            .Select(p => p.ProviderReference)
            .FirstOrDefault());
}
