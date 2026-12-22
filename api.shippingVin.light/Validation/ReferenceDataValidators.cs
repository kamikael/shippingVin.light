using FluentValidation;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Cities;
using shared.shippingVin.light.Contracts.Settings;
using shared.shippingVin.light.Geo;

namespace api.shippingVin.light.Validation;

public sealed class SaveCityRequestValidator : AbstractValidator<SaveCityRequest>
{
    public SaveCityRequestValidator()
    {
        RuleFor(r => r.Name)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Le nom de la ville est obligatoire.")
            .MaximumLength(80).WithMessage("Le nom ne doit pas dépasser 80 caractères.");

        RuleFor(r => r.DeliveryFee)
            .GreaterThanOrEqualTo(0).WithMessage("Les frais de livraison ne peuvent pas être négatifs.")
            .LessThan(10_000_000_000m).WithMessage("Frais de livraison trop élevés.")
            .Must(fee => fee == decimal.Truncate(fee)).WithMessage("Les frais de livraison sont en FCFA, sans décimales.");

        RuleFor(r => r.Status).IsInEnum().WithMessage("Statut de ville inconnu.");
        RuleFor(r => r.Latitude).ValidLatitude();
        RuleFor(r => r.Longitude).ValidLongitude();
        RuleFor(r => r.DeliveryRadiusKm)
            .InclusiveBetween(DeliveryZone.MinRadiusKm, DeliveryZone.MaxRadiusKm)
            .WithMessage($"Le rayon de livraison doit être compris entre {DeliveryZone.MinRadiusKm} et {DeliveryZone.MaxRadiusKm} km.");

        RuleFor(r => r.CountryCode)
            .Matches("^[A-Za-z]{2}$").When(r => r.CountryCode is not null)
            .WithMessage("Code pays invalide (2 lettres, ex. CM).");

        RuleFor(r => r.TimeZoneId)
            .Must(id => TimeZoneInfo.TryFindSystemTimeZoneById(id!, out _)).When(r => r.TimeZoneId is not null)
            .WithMessage("Fuseau horaire inconnu (ex. Africa/Douala).");
    }
}

public sealed class SaveCategoryRequestValidator : AbstractValidator<SaveCategoryRequest>
{
    public SaveCategoryRequestValidator()
    {
        RuleFor(r => r.Name)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Le nom de la catégorie est obligatoire.")
            .MaximumLength(60).WithMessage("Le nom ne doit pas dépasser 60 caractères.");

        RuleFor(r => r.Group).IsInEnum().WithMessage("Groupe inconnu (Wine, Beer, Champagne, Other).");
        RuleFor(r => r.DisplayOrder).InclusiveBetween(0, 1000).WithMessage("Ordre d'affichage invalide (0 à 1000).");
    }
}

public sealed class UpdatePlatformSettingsRequestValidator : AbstractValidator<UpdatePlatformSettingsRequest>
{
    public UpdatePlatformSettingsRequestValidator()
    {
        RuleFor(r => r.CommissionPercent)
            .InclusiveBetween(0, 100).WithMessage("La commission doit être comprise entre 0 et 100 %.")
            .Must(p => decimal.Round(p, 2) == p).WithMessage("La commission accepte au plus 2 décimales.");

        RuleFor(r => r.MinimumAge)
            .InclusiveBetween(16, 25).WithMessage("L'âge minimum doit être compris entre 16 et 25 ans.");

        RuleFor(r => r.StoreAcceptanceTimeoutMinutes)
            .InclusiveBetween(1, 120).WithMessage("Le délai d'acceptation doit être compris entre 1 et 120 minutes.");

        RuleFor(r => r.DriverSearchTimeoutMinutes)
            .InclusiveBetween(1, 120).WithMessage("Le délai de recherche d'un livreur doit être compris entre 1 et 120 minutes.");

        RuleFor(r => r.WeeklyOfferTitle)
            .MaximumLength(WeeklyOffer.TitleMaxLength)
            .WithMessage($"Titre de l'offre trop long ({WeeklyOffer.TitleMaxLength} caractères maximum).");
        RuleFor(r => r.WeeklyOfferDetails)
            .MaximumLength(WeeklyOffer.DetailsMaxLength)
            .WithMessage($"Détail de l'offre trop long ({WeeklyOffer.DetailsMaxLength} caractères maximum).");
        RuleFor(r => r.WeeklyOfferTitle)
            .NotEmpty().When(r => !string.IsNullOrWhiteSpace(r.WeeklyOfferDetails) || r.WeeklyOfferEndsOn is not null)
            .WithMessage("Indiquez le titre de l'offre (ex. « -15 % sur les champagnes »), ou videz les autres champs.");

        RuleFor(r => r)
            .Must(r => r.MtnMobileMoneyEnabled || r.OrangeMoneyEnabled || r.CashOnDeliveryEnabled)
            .OverridePropertyName("PaymentMethods")
            .WithMessage("Au moins un moyen de paiement doit rester actif.");
    }
}
