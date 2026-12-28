using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Settings;
using api.shippingVin.light.Storage;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Storage;
using shared.shippingVin.light.Validation;

namespace api.shippingVin.light.Validation;

/// <summary>« Devenir livreur » : mêmes règles qu'un compte client (âge légal) + ville active, véhicule, engagement.</summary>
public sealed class RegisterDriverRequestValidator : AbstractValidator<RegisterDriverRequest>
{
    public RegisterDriverRequestValidator(AppDbContext db, ISettingsService settings, IOptions<PhoneOptions> phone, TimeProvider time)
    {
        RuleFor(r => r.FullName).ValidFullName();
        RuleFor(r => r.PhoneNumber).ValidPhoneNumber(phone.Value.DefaultCountryCode);
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.Password).ValidPassword();
        RuleFor(r => r.Vehicle).IsInEnum().WithMessage("Choisissez votre véhicule.");
        RuleFor(r => r.CityId)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Choisissez la ville où vous livrez.")
            .MustAsync((id, ct) => db.Cities.AnyAsync(c => c.Id == id && c.Status == CityStatus.Active, ct))
            .WithMessage("Cette ville n'est pas encore ouverte.");

        RuleFor(r => r.DateOfBirth)
            .Cascade(CascadeMode.Stop)
            .Must(d => d < Today(time)).WithMessage("Date de naissance invalide.")
            .CustomAsync(async (dateOfBirth, context, cancellationToken) =>
            {
                var minimumAge = (await settings.GetAsync(cancellationToken)).MinimumAge;
                if (AgeCalculator.AgeOn(dateOfBirth, Today(time)) < minimumAge)
                {
                    context.AddFailure(new FluentValidation.Results.ValidationFailure(
                        nameof(RegisterDriverRequest.DateOfBirth), $"Vous devez avoir au moins {minimumAge} ans pour livrer.")
                    {
                        ErrorCode = "underage"
                    });
                }
            });

        RuleFor(r => r.AcceptTerms)
            .Equal(true).WithMessage("Certifiez vos informations et engagez-vous à vérifier l'âge de chaque client.");
    }

    private static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
}

public sealed class SubmitDriverDocumentRequestValidator : AbstractValidator<SubmitDriverDocumentRequest>
{
    public SubmitDriverDocumentRequestValidator(FileUrls fileUrls)
    {
        RuleFor(r => r.Type).IsInEnum().WithMessage("Type de document inconnu.");
        RuleFor(r => r.FileUrl)
            .Must(fileUrls.IsPrivateFile)
            .WithMessage("Document invalide : envoyez le fichier via l'envoi de fichier (catégorie DriverDocument).");
    }
}

public sealed class SetDriverPhotoRequestValidator : AbstractValidator<SetDriverPhotoRequest>
{
    public SetDriverPhotoRequestValidator(FileUrls fileUrls)
    {
        RuleFor(r => r.PhotoUrl)
            .Must(url => fileUrls.IsPublicFile(url, FileFolders.Profiles))
            .WithMessage("Photo invalide : envoyez l'image via l'envoi de fichier (catégorie Profile).");
    }
}

public sealed class RejectDriverRequestValidator : AbstractValidator<RejectDriverRequest>
{
    public RejectDriverRequestValidator()
    {
        RuleFor(r => r.Reason)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Indiquez le motif du refus : le livreur le verra.")
            .MaximumLength(api.shippingVin.light.Drivers.Driver.RejectionReasonMaxLength)
            .WithMessage($"Motif trop long ({api.shippingVin.light.Drivers.Driver.RejectionReasonMaxLength} caractères maximum).");
    }
}

public sealed class RecordCashRemittanceRequestValidator : AbstractValidator<RecordCashRemittanceRequest>
{
    public RecordCashRemittanceRequestValidator()
    {
        RuleFor(r => r.Amount)
            .GreaterThan(0).WithMessage("Indiquez le montant rendu.")
            .Must(a => a == decimal.Truncate(a)).WithMessage("Montant en FCFA, sans centimes.")
            .LessThanOrEqualTo(99_999_999).WithMessage("Montant trop élevé.");
    }
}
