using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

public static class OrderMapping
{
    /// <summary>Vue client : sans la commission (donnée interne plateforme / magasin). Product.Store doit être chargé.</summary>
    public static OrderResponse ToClientResponse(this OrderGroup order)
    {
        var store = order.Rows[0].Product.Store;
        return new OrderResponse(
            order.Reference,
            order.Status,
            store.Id,
            store.Name,
            order.PaymentMethod,
            order.Subtotal,
            order.DeliveryFee,
            order.Total,
            order.Rows.Select(r => new OrderLineResponse(r.ProductId, r.ProductName, r.UnitPrice, r.Quantity, r.Total)).ToList(),
            new DeliveryAddressResponse(order.DeliveryLatitude, order.DeliveryLongitude, order.DeliveryLandmark, order.DeliveryPhone),
            order.RejectionReason,
            order.CreatedAt,
            order.StoreAcceptedAt,
            order.DriverAcceptedAt,
            order.PaidAt,
            order.DeliveredAt,
            OrderStateMachine.CanCancelByClient(order.Status),
            OrderStateMachine.CanChangeDeliveryLocation(order.Status),
            OrderStateMachine.CanPay(order.Status),
            OrderStateMachine.CanChangePaymentMethod(order.Status),
            order.Status is OrderStatus.RejectedByStore or OrderStatus.Expired);
    }
}
