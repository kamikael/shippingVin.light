using FluentValidation;
using shared.shippingVin.light.Contracts.Offers;

namespace api.shippingVin.light.Validation;

public sealed class SaveStoreOfferRequestValidator : AbstractValidator<SaveStoreOfferRequest>
{
    public SaveStoreOfferRequestValidator()
    {
        RuleFor(r => r.Title)
            .Cascade(CascadeMode.Stop)
            .Must(t => !string.IsNullOrWhiteSpace(t)).WithMessage("Indiquez l'offre (ex. « -15 % sur les champagnes »).")
            .Must(t => t.Trim().Length <= StoreOfferRules.TitleMaxLength)
            .WithMessage($"Offre trop longue ({StoreOfferRules.TitleMaxLength} caractères maximum).");

        RuleFor(r => r.Details)
            .Must(d => d is null || d.Trim().Length <= StoreOfferRules.DetailsMaxLength)
            .WithMessage($"Précision trop longue ({StoreOfferRules.DetailsMaxLength} caractères maximum).");
    }
}
