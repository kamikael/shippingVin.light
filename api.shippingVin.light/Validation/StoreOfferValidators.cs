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

public sealed class RejectOfferRequestValidator : AbstractValidator<RejectOfferRequest>
{
    public RejectOfferRequestValidator()
    {
        RuleFor(r => r.Reason)
            .Cascade(CascadeMode.Stop)
            .Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage("Le motif du refus est obligatoire.")
            .Must(r => r.Trim().Length <= StoreOfferRules.RejectionReasonMaxLength)
            .WithMessage($"Le motif ne doit pas dépasser {StoreOfferRules.RejectionReasonMaxLength} caractères.");
    }
}
