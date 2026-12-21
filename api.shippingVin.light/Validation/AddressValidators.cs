using FluentValidation;
using shared.shippingVin.light.Contracts.Addresses;

namespace api.shippingVin.light.Validation;

public sealed class SaveAddressRequestValidator : AbstractValidator<SaveAddressRequest>
{
    public SaveAddressRequestValidator()
    {
        RuleFor(r => r.Label)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Donnez un nom à l'adresse (Maison, Bureau…).")
            .MaximumLength(AddressText.LabelMaxLength).WithMessage($"Nom trop long ({AddressText.LabelMaxLength} caractères maximum).");

        RuleFor(r => r.CityId).NotEmpty().WithMessage("Choisissez la ville.");

        RuleFor(r => r.District)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Indiquez le quartier.")
            .MaximumLength(AddressText.DistrictMaxLength).WithMessage($"Quartier trop long ({AddressText.DistrictMaxLength} caractères maximum).");

        RuleFor(r => r.Street)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Indiquez la rue ou un point de repère.")
            .MaximumLength(AddressText.StreetMaxLength).WithMessage($"Texte trop long ({AddressText.StreetMaxLength} caractères maximum).");

        RuleFor(r => r.Details)
            .MaximumLength(AddressText.DetailsMaxLength).WithMessage($"Précisions trop longues ({AddressText.DetailsMaxLength} caractères maximum).");

        RuleFor(r => r)
            .Must(r => r.Latitude.HasValue == r.Longitude.HasValue)
            .OverridePropertyName("Position")
            .WithMessage("Position incomplète : latitude et longitude vont ensemble.");
        RuleFor(r => r.Latitude!.Value).ValidLatitude().OverridePropertyName(nameof(SaveAddressRequest.Latitude)).When(r => r.Latitude.HasValue);
        RuleFor(r => r.Longitude!.Value).ValidLongitude().OverridePropertyName(nameof(SaveAddressRequest.Longitude)).When(r => r.Longitude.HasValue);
    }
}
