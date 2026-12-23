using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Storage;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Validation;

public sealed class RegisterStoreRequestValidator : AbstractValidator<RegisterStoreRequest>
{
    public RegisterStoreRequestValidator(AppDbContext db, IOptions<PhoneOptions> phone)
    {
        RuleFor(r => r.OwnerFullName).ValidFullName();
        RuleFor(r => r.Email).ValidEmail();
        RuleFor(r => r.PhoneNumber).ValidPhoneNumber(phone.Value.DefaultCountryCode);
        RuleFor(r => r.Password).ValidPassword();
        StoreRules.Apply(this, r => r.StoreName, r => r.Address, r => r.CityIds, r => r.Latitude, r => r.Longitude, db);

        RuleFor(r => r.AcceptTerms)
            .Equal(true).WithMessage("Vous devez accepter les conditions d'utilisation.");
    }
}

public sealed class UpdateStoreProfileRequestValidator : AbstractValidator<UpdateStoreProfileRequest>
{
    public UpdateStoreProfileRequestValidator(AppDbContext db, IOptions<PhoneOptions> phone, FileUrls fileUrls)
    {
        RuleFor(r => r.PhoneNumber).ValidPhoneNumber(phone.Value.DefaultCountryCode);
        StoreRules.Apply(this, r => r.Name, r => r.Address, r => r.CityIds, r => r.Latitude, r => r.Longitude, db);

        RuleFor(r => r.LogoUrl)
            .Must(fileUrls.IsStoreImage).When(r => r.LogoUrl is not null)
            .WithMessage("Logo invalide : envoyez l'image via l'envoi de fichier (catégorie Store).");
        RuleFor(r => r.FacadePhotoUrl)
            .Must(fileUrls.IsStoreImage).When(r => r.FacadePhotoUrl is not null)
            .WithMessage("Photo de façade invalide : envoyez l'image via l'envoi de fichier (catégorie Store).");
    }
}

/// <summary>Horaires cohérents : les 7 jours, chacun une fois ; un jour ouvert a une ouverture ≠ fermeture.</summary>
public sealed class UpdateOpeningHoursRequestValidator : AbstractValidator<UpdateOpeningHoursRequest>
{
    public UpdateOpeningHoursRequestValidator()
    {
        RuleFor(r => r.Days)
            .Cascade(CascadeMode.Stop)
            .NotNull().WithMessage("Les horaires sont obligatoires.")
            .Must(days => days.Count == 7 && days.Select(d => d.DayOfWeek).Distinct().Count() == 7)
                .WithMessage("Indiquez les horaires des 7 jours de la semaine, chacun une seule fois.");

        RuleForEach(r => r.Days).ChildRules(day =>
        {
            day.RuleFor(d => d.DayOfWeek)
                .IsInEnum().WithMessage("Jour invalide (0 = dimanche … 6 = samedi).");
            day.RuleFor(d => d.Closes)
                .NotEqual(d => d.Opens).When(d => !d.IsClosed)
                .WithMessage("L'heure de fermeture doit être différente de l'heure d'ouverture (cochez « fermé » si le magasin n'ouvre pas).");
        });
    }
}

public sealed class SubmitStoreDocumentRequestValidator : AbstractValidator<SubmitStoreDocumentRequest>
{
    public SubmitStoreDocumentRequestValidator(FileUrls fileUrls)
    {
        RuleFor(r => r.Type).IsInEnum().WithMessage("Type de document inconnu.");
        RuleFor(r => r.FileUrl)
            .Must(fileUrls.IsPrivateFile)
            .WithMessage("Document invalide : envoyez le fichier via l'envoi de fichier (catégorie StoreDocument).");
    }
}

public sealed class RejectStoreRequestValidator : AbstractValidator<RejectStoreRequest>
{
    public RejectStoreRequestValidator()
    {
        RuleFor(r => r.Reason)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Le motif du refus est obligatoire.")
            .MaximumLength(300).WithMessage("Le motif ne doit pas dépasser 300 caractères.");
    }
}

/// <summary>Règles communes à l'inscription et à la modification d'un magasin.</summary>
internal static class StoreRules
{
    public static void Apply<T>(
        AbstractValidator<T> validator,
        System.Linq.Expressions.Expression<Func<T, string>> name,
        System.Linq.Expressions.Expression<Func<T, string>> address,
        System.Linq.Expressions.Expression<Func<T, IReadOnlyList<Guid>>> cityIds,
        System.Linq.Expressions.Expression<Func<T, double>> latitude,
        System.Linq.Expressions.Expression<Func<T, double>> longitude,
        AppDbContext db)
    {
        validator.RuleFor(name)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Le nom du magasin est obligatoire.")
            .MaximumLength(120).WithMessage("Le nom du magasin ne doit pas dépasser 120 caractères.");

        validator.RuleFor(address)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("L'adresse est obligatoire.")
            .MaximumLength(250).WithMessage("L'adresse ne doit pas dépasser 250 caractères.");

        validator.RuleFor(cityIds)
            .Cascade(CascadeMode.Stop)
            .Must(ids => ids is { Count: > 0 }).WithMessage("Choisissez au moins une ville où vous vendez.")
            .Must(ids => ids.Distinct().Count() <= StoreCityRules.MaxCities)
            .WithMessage($"{StoreCityRules.MaxCities} villes au plus.")
            .MustAsync(async (ids, ct) =>
            {
                var distinct = ids.Distinct().ToList();
                return await db.Cities.CountAsync(c => distinct.Contains(c.Id) && c.Status == CityStatus.Active, ct) == distinct.Count;
            })
            .WithMessage("Ville inconnue ou pas encore desservie.");

        validator.RuleFor(latitude).ValidLatitude();
        validator.RuleFor(longitude).ValidLongitude();

        var lat = latitude.Compile();
        var lng = longitude.Compile();
        validator.RuleFor(x => x)
            .Must(x => !(lat(x) == 0 && lng(x) == 0))
            .OverridePropertyName("Position")
            .WithMessage("Position GPS manquante : utilisez « Me localiser » sur l'emplacement du magasin.");
    }
}
