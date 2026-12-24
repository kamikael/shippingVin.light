using FluentValidation;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Validation;

// Validateurs des commandes et paiements, partagés : l'API les applique à chaque requête, l'app et le
// back-office peuvent les appliquer avant l'envoi (mêmes règles, mêmes messages).

public sealed class CreateOrderRequestValidator : AbstractValidator<CreateOrderRequest>
{
    /// <param name="defaultCountryCode">Indicatif des numéros saisis sans indicatif (API : section « Phone »).</param>
    public CreateOrderRequestValidator(string defaultCountryCode = PhoneNumbers.CameroonCountryCode)
    {
        RuleFor(r => r.StoreId).NotEmpty().WithMessage("Magasin manquant.");
        RuleFor(r => r.PaymentMethod).IsInEnum().WithMessage("Choisissez un moyen de paiement.");

        RuleFor(r => r.Lines)
            .NotEmpty().WithMessage("Votre panier est vide.")
            .Must(l => l is null || l.Count <= OrderLimits.MaxLines)
            .WithMessage($"Pas plus de {OrderLimits.MaxLines} produits différents par commande.");
        RuleForEach(r => r.Lines).ChildRules(line =>
        {
            line.RuleFor(l => l.ProductId).NotEmpty().WithMessage("Produit manquant.");
            line.RuleFor(l => l.Quantity).ValidQuantity();
        });

        RuleFor(r => r.Delivery).NotNull().WithMessage("Adresse de livraison manquante.");
        When(r => r.Delivery is not null, () =>
        {
            RuleFor(r => r.Delivery.Phone).ValidPhoneNumber(defaultCountryCode);

            RuleFor(r => r.Delivery)
                .Must(d => d.Latitude.HasValue == d.Longitude.HasValue)
                .WithMessage("Position incomplète : latitude et longitude vont ensemble.");
            RuleFor(r => r.Delivery.Latitude).InclusiveBetween(-90, 90).When(r => r.Delivery.Latitude.HasValue)
                .WithMessage("Position invalide.");
            RuleFor(r => r.Delivery.Longitude).InclusiveBetween(-180, 180).When(r => r.Delivery.Longitude.HasValue)
                .WithMessage("Position invalide.");

            // Sans GPS (ou permission refusée) le client commande quand même, mais le livreur a besoin d'un repère.
            RuleFor(r => r.Delivery.Landmark)
                .NotEmpty().When(r => r.Delivery.Latitude is null)
                .WithMessage("Indiquez un repère (ex. « face pharmacie du Rond-point ») pour que le livreur vous trouve.");
            RuleFor(r => r.Delivery.Landmark)
                .MaximumLength(DeliveryLandmark.MaxLength)
                .WithMessage($"Repère trop long ({DeliveryLandmark.MaxLength} caractères maximum).");
        });
    }
}

/// <summary>« Me localiser » depuis le suivi : mêmes règles de position et de repère qu'à la création.</summary>
public sealed class UpdateDeliveryLocationRequestValidator : AbstractValidator<UpdateDeliveryLocationRequest>
{
    public UpdateDeliveryLocationRequestValidator()
    {
        RuleFor(r => r)
            .Must(r => r.Latitude.HasValue == r.Longitude.HasValue)
            .OverridePropertyName("Position")
            .WithMessage("Position incomplète : latitude et longitude vont ensemble.");
        RuleFor(r => r.Latitude).InclusiveBetween(-90, 90).When(r => r.Latitude.HasValue).WithMessage("Position invalide.");
        RuleFor(r => r.Longitude).InclusiveBetween(-180, 180).When(r => r.Longitude.HasValue).WithMessage("Position invalide.");

        RuleFor(r => r.Landmark)
            .NotEmpty().When(r => r.Latitude is null)
            .WithMessage("Sans position, indiquez des précisions (ex. « face pharmacie du Rond-point ») : le livreur vous appellera.");
        RuleFor(r => r.Landmark)
            .MaximumLength(DeliveryLandmark.MaxLength)
            .WithMessage($"Précisions trop longues ({DeliveryLandmark.MaxLength} caractères maximum).");
    }
}

public sealed class CancelOrderRequestValidator : AbstractValidator<CancelOrderRequest>
{
    public CancelOrderRequestValidator()
    {
        RuleFor(r => r.Reason)
            .MaximumLength(OrderLimits.ReasonMaxLength)
            .WithMessage($"Motif trop long ({OrderLimits.ReasonMaxLength} caractères maximum).");
    }
}

public sealed class RejectOrderRequestValidator : AbstractValidator<RejectOrderRequest>
{
    public RejectOrderRequestValidator()
    {
        RuleFor(r => r.Reason).IsInEnum().WithMessage("Choisissez un motif de refus.");
        RuleFor(r => r.Details)
            .NotEmpty().When(r => r.Reason == OrderRejectionReason.Other)
            .WithMessage("Précisez le motif du refus.");
        RuleFor(r => r.Details)
            .MaximumLength(OrderLimits.RejectDetailsMaxLength)
            .WithMessage($"Motif trop long ({OrderLimits.RejectDetailsMaxLength} caractères maximum).");
    }
}

public sealed class ChangePaymentMethodRequestValidator : AbstractValidator<ChangePaymentMethodRequest>
{
    public ChangePaymentMethodRequestValidator()
    {
        RuleFor(r => r.PaymentMethod).IsInEnum().WithMessage("Moyen de paiement inconnu.");
    }
}

public sealed class InitiatePaymentRequestValidator : AbstractValidator<InitiatePaymentRequest>
{
    /// <param name="defaultCountryCode">Indicatif des numéros saisis sans indicatif (API : section « Phone »).</param>
    public InitiatePaymentRequestValidator(string defaultCountryCode = PhoneNumbers.CameroonCountryCode)
    {
        RuleFor(r => r.PhoneNumber).ValidPhoneNumber(defaultCountryCode);
    }
}
