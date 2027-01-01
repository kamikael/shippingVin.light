using api.shippingVin.light.Devices;
using FluentValidation;
using shared.shippingVin.light.Contracts.Devices;

namespace api.shippingVin.light.Validation;

public sealed class RegisterDeviceRequestValidator : AbstractValidator<RegisterDeviceRequest>
{
    public RegisterDeviceRequestValidator()
    {
        RuleFor(r => r.FcmToken)
            .NotEmpty().WithMessage("Jeton de notification manquant.")
            .MaximumLength(Device.FcmTokenMaxLength).WithMessage("Jeton de notification trop long.");
        RuleFor(r => r.Platform).IsInEnum().WithMessage("Plateforme inconnue (Android ou iOS).");
        RuleFor(r => r.AppVersion).MaximumLength(Device.AppVersionMaxLength).WithMessage("Version de l'app trop longue.");
    }
}
