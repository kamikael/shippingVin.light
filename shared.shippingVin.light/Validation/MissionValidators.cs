using FluentValidation;
using shared.shippingVin.light.Contracts.Drivers;

namespace shared.shippingVin.light.Validation;

/// <summary>Aucune bouteille remise sans contrôle d'âge : case cochée et pièce indiquée.</summary>
public sealed class DeliverMissionRequestValidator : AbstractValidator<DeliverMissionRequest>
{
    public DeliverMissionRequestValidator()
    {
        RuleFor(r => r.IdVerified)
            .Equal(true).WithMessage("Vérifiez la pièce d'identité : le client doit être majeur.").WithErrorCode("age_not_verified");
        RuleFor(r => r.IdDocument)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Indiquez la pièce présentée.")
            .IsInEnum().WithMessage("Pièce inconnue.");
        RuleFor(r => r.AmountReceived!.Value)
            .GreaterThanOrEqualTo(0).WithMessage("Montant invalide.")
            .Must(a => a == decimal.Truncate(a)).WithMessage("Montant en FCFA, sans centimes.")
            .LessThanOrEqualTo(99_999_999).WithMessage("Montant trop élevé.")
            .OverridePropertyName(nameof(DeliverMissionRequest.AmountReceived))
            .When(r => r.AmountReceived.HasValue);
    }
}

public sealed class AbandonMissionRequestValidator : AbstractValidator<AbandonMissionRequest>
{
    public AbandonMissionRequestValidator()
    {
        RuleFor(r => r.Reason).IsInEnum().WithMessage("Choisissez pourquoi vous ne pouvez plus faire la mission.");
    }
}

public sealed class FailMissionRequestValidator : AbstractValidator<FailMissionRequest>
{
    public FailMissionRequestValidator()
    {
        RuleFor(r => r.Reason).IsInEnum().WithMessage("Choisissez le motif de l'échec.");
    }
}
