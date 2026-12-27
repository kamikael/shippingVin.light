using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Validation;

namespace api.shippingVin.light.Tests.Shared;

/// <summary>Contrats partagés : validateurs et libellés communs à l'API, à l'app et au back-office.</summary>
public sealed class SharedOrderContractsTests
{
    private static CreateOrderRequest Order(int quantity, string phone = "690000099") => new(
        Guid.NewGuid(),
        [new OrderLineRequest(Guid.NewGuid(), quantity)],
        PaymentMethod.CashOnDelivery,
        new DeliveryAddressRequest(4.05, 9.76, "Face pharmacie", phone));

    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    [InlineData(OrderLimits.MaxQuantityPerLine, true)]
    [InlineData(OrderLimits.MaxQuantityPerLine + 1, false)]
    public void Quantities_must_be_positive(int quantity, bool valid) =>
        Assert.Equal(valid, new CreateOrderRequestValidator().Validate(Order(quantity)).IsValid);

    [Theory]
    [InlineData("690000099", true)]
    [InlineData("+237 6 90 00 00 99", true)]
    [InlineData("69000", false)]
    [InlineData("", false)]
    public void Phone_numbers_follow_the_same_rule_everywhere(string phone, bool valid)
    {
        Assert.Equal(valid, new CreateOrderRequestValidator().Validate(Order(1, phone)).IsValid);
        Assert.Equal(valid, new InitiatePaymentRequestValidator().Validate(new InitiatePaymentRequest(phone)).IsValid);
    }

    [Fact]
    public void Order_can_be_created_before_giving_the_address()
    {
        // Écran 08 : l'adresse vient après l'accord du magasin et du livreur (écran 09 ou suivi 11b).
        var withoutAddress = Order(1) with { Delivery = new DeliveryAddressRequest(null, null, null, "690000099") };
        Assert.True(new CreateOrderRequestValidator().Validate(withoutAddress).IsValid);

        var withoutPhone = Order(1) with { Delivery = new DeliveryAddressRequest(null, null, null, "") };
        Assert.False(new CreateOrderRequestValidator().Validate(withoutPhone).IsValid);

        // Quand le client donne l'adresse plus tard, il faut au moins la position ou des précisions.
        Assert.False(new UpdateDeliveryLocationRequestValidator().Validate(new UpdateDeliveryLocationRequest(null, null, null)).IsValid);
    }

    [Fact]
    public void Other_rejection_reason_needs_details()
    {
        var validator = new RejectOrderRequestValidator();
        Assert.False(validator.Validate(new RejectOrderRequest(OrderRejectionReason.Other, " ")).IsValid);
        Assert.True(validator.Validate(new RejectOrderRequest(OrderRejectionReason.Other, "Livreur absent")).IsValid);
        Assert.True(validator.Validate(new RejectOrderRequest(OrderRejectionReason.OutOfStock, null)).IsValid);
    }

    [Fact]
    public void Every_order_status_has_a_french_label()
    {
        foreach (var status in Enum.GetValues<OrderStatus>())
        {
            Assert.NotEqual(status.ToString(), OrderStatusLabels.Of(status));
        }

        Assert.Equal("En attente de paiement", OrderStatusLabels.Of(OrderStatus.AwaitingPayment));
        Assert.Equal("en attente de paiement", OrderStatusLabels.InSentence(OrderStatus.AwaitingPayment));
    }

    /// <summary>Aucun DTO dupliqué : l'API et le back-office n'ont aucun type du même nom qu'un contrat partagé.</summary>
    [Fact]
    public void Api_and_back_office_do_not_redefine_shared_contracts()
    {
        var shared = typeof(CreateOrderRequest).Assembly.GetTypes()
            .Where(t => t.IsPublic && t.Namespace?.StartsWith("shared.shippingVin.light.Contracts") == true)
            .Select(t => t.Name)
            .ToHashSet();

        var duplicates = new[] { typeof(api.shippingVin.light.Orders.OrderService).Assembly, typeof(admin.shippingVin.light.Api.ApiHttp).Assembly }
            .SelectMany(a => a.GetTypes())
            .Where(t => shared.Contains(t.Name))
            .Select(t => t.FullName)
            .ToList();

        Assert.Empty(duplicates);
    }
}
