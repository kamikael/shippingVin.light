using FluentValidation;

namespace api.shippingVin.light.Validation;

/// <summary>Règles réutilisées par plusieurs validateurs (mêmes messages partout).</summary>
public static class CommonRules
{
    public static IRuleBuilderOptions<T, string> ValidFullName<T>(this IRuleBuilderInitial<T, string> rule) => rule
        .Cascade(CascadeMode.Stop)
        .NotEmpty().WithMessage("Le nom complet est obligatoire.")
        .MinimumLength(2).WithMessage("Le nom complet est trop court.")
        .MaximumLength(150).WithMessage("Le nom complet ne doit pas dépasser 150 caractères.");

    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilderInitial<T, string> rule) => rule
        .Cascade(CascadeMode.Stop)
        .NotEmpty().WithMessage("L'e-mail est obligatoire.")
        .EmailAddress().WithMessage("Adresse e-mail invalide.")
        .MaximumLength(256);

    public static IRuleBuilderOptions<T, string> ValidPassword<T>(this IRuleBuilderInitial<T, string> rule) => rule
        .Cascade(CascadeMode.Stop)
        .NotEmpty().WithMessage("Le mot de passe est obligatoire.")
        .MinimumLength(8).WithMessage("Le mot de passe doit contenir au moins 8 caractères.")
        .Matches("[A-Za-z]").WithMessage("Le mot de passe doit contenir au moins une lettre.")
        .Matches("[0-9]").WithMessage("Le mot de passe doit contenir au moins un chiffre.");

    public static IRuleBuilderOptions<T, double> ValidLatitude<T>(this IRuleBuilder<T, double> rule) => rule
        .InclusiveBetween(-90, 90).WithMessage("Latitude invalide.");

    public static IRuleBuilderOptions<T, double> ValidLongitude<T>(this IRuleBuilder<T, double> rule) => rule
        .InclusiveBetween(-180, 180).WithMessage("Longitude invalide.");
}
