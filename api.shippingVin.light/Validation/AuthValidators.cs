using shared.shippingVin.light.Validation;
using api.shippingVin.light.Auth;
using api.shippingVin.light.Settings;
using FluentValidation;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Contracts.Auth;

namespace api.shippingVin.light.Validation;

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator(ISettingsService settings, IOptions<PhoneOptions> phone, TimeProvider time)
    {
        RuleFor(r => r.FullName).ValidFullName();
        RuleFor(r => r.PhoneNumber).ValidPhoneNumber(phone.Value.DefaultCountryCode);
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.Password).ValidPassword();

        // Contrôle de l'âge légal : la date de naissance déclarée doit donner l'âge minimum (paramètre admin) aujourd'hui.
        RuleFor(r => r.DateOfBirth)
            .Cascade(CascadeMode.Stop)
            .Must(d => d < Today(time)).WithMessage("Date de naissance invalide.")
            .Must(d => AgeCalculator.AgeOn(d, Today(time)) <= 120).WithMessage("Date de naissance invalide.")
            .CustomAsync(async (dateOfBirth, context, cancellationToken) =>
            {
                var minimumAge = (await settings.GetAsync(cancellationToken)).MinimumAge;
                if (AgeCalculator.AgeOn(dateOfBirth, Today(time)) < minimumAge)
                {
                    context.AddFailure(new FluentValidation.Results.ValidationFailure(
                        nameof(RegisterRequest.DateOfBirth),
                        $"Vous devez avoir au moins {minimumAge} ans pour créer un compte.")
                    {
                        ErrorCode = "underage"
                    });
                }
            });

        RuleFor(r => r.AcceptTerms)
            .Equal(true).WithMessage("Vous devez certifier être majeur(e) et accepter les conditions d'utilisation.");
    }

    private static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(r => r.Identifier).NotEmpty().WithMessage("Saisissez votre téléphone ou votre e-mail.");
        RuleFor(r => r.Password).NotEmpty().WithMessage("Saisissez votre mot de passe.");
    }
}

public sealed class RefreshTokenRequestValidator : AbstractValidator<RefreshTokenRequest>
{
    public RefreshTokenRequestValidator() => RuleFor(r => r.RefreshToken).NotEmpty();
}

public sealed class LogoutRequestValidator : AbstractValidator<LogoutRequest>
{
    public LogoutRequestValidator() => RuleFor(r => r.RefreshToken).NotEmpty();
}

public sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(r => r.FullName)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Le nom complet est obligatoire.")
            .MinimumLength(2).WithMessage("Le nom complet est trop court.")
            .MaximumLength(150).WithMessage("Le nom complet ne doit pas dépasser 150 caractères.");
    }
}
