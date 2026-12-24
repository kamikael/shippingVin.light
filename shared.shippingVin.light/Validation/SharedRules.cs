using FluentValidation;

namespace shared.shippingVin.light.Validation;

/// <summary>Règles FluentValidation communes à l'API, à l'app et au back-office (mêmes messages partout).</summary>
public static class SharedRules
{
    /// <summary>Téléphone normalisable en E.164 ; au Cameroun : +237 et 9 chiffres.</summary>
    public static IRuleBuilderOptions<T, string> ValidPhoneNumber<T>(
        this IRuleBuilderInitial<T, string> rule, string defaultCountryCode = PhoneNumbers.CameroonCountryCode) => rule
        .Cascade(CascadeMode.Stop)
        .NotEmpty().WithMessage("Le téléphone est obligatoire.")
        .Must(p => PhoneNumbers.TryNormalize(p, defaultCountryCode, out _))
            .WithMessage("Numéro de téléphone invalide (Cameroun : +237 suivi de 9 chiffres).");

    /// <summary>Quantité d'une ligne : au moins 1, au plus <see cref="Contracts.Orders.OrderLimits.MaxQuantityPerLine"/>.</summary>
    public static IRuleBuilderOptions<T, int> ValidQuantity<T>(this IRuleBuilder<T, int> rule) => rule
        .InclusiveBetween(1, Contracts.Orders.OrderLimits.MaxQuantityPerLine)
        .WithMessage($"La quantité doit être comprise entre 1 et {Contracts.Orders.OrderLimits.MaxQuantityPerLine}.");
}
