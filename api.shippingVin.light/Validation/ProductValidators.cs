using api.shippingVin.light.Data;
using api.shippingVin.light.Products;
using api.shippingVin.light.Storage;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Products;
using shared.shippingVin.light.Storage;

namespace api.shippingVin.light.Validation;

/// <summary>Règles communes à la création et à la modification d'un produit.</summary>
public sealed class ProductFieldsValidator : AbstractValidator<IProductFields>
{
    public ProductFieldsValidator(AppDbContext db, TimeProvider time)
    {
        RuleFor(p => p.Name)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Le nom du produit est obligatoire.")
            .MaximumLength(150).WithMessage("Le nom ne doit pas dépasser 150 caractères.");

        RuleFor(p => p.CategoryId)
            .MustAsync((id, ct) => db.Categories.AnyAsync(c => c.Id == id && c.IsActive, ct))
            .WithMessage("Catégorie inconnue ou désactivée.");

        RuleFor(p => p.Description)
            .MaximumLength(2000).WithMessage("La description ne doit pas dépasser 2000 caractères.");

        RuleFor(p => p.Price)
            .Cascade(CascadeMode.Stop)
            .GreaterThan(0).WithMessage("Le prix doit être supérieur à 0.")
            .LessThan(10_000_000_000m).WithMessage("Prix trop élevé.")
            .Must(IsWholeAmount).WithMessage("Le prix est en FCFA, sans décimales.");

        RuleFor(p => p.PromoPrice!.Value)
            .Cascade(CascadeMode.Stop)
            .GreaterThan(0).WithMessage("Le prix promo doit être supérieur à 0.")
            .LessThan(p => p.Price).WithMessage("Le prix promo doit être inférieur au prix.")
            .Must(IsWholeAmount).WithMessage("Le prix promo est en FCFA, sans décimales.")
            .OverridePropertyName(nameof(IProductFields.PromoPrice))
            .When(p => p.PromoPrice is not null);

        RuleFor(p => p.VolumeCl)
            .InclusiveBetween(1, 10_000).When(p => p.VolumeCl is not null)
            .WithMessage("Volume invalide (en cl, ex. 75).");

        RuleFor(p => p.AlcoholDegree!.Value)
            .Cascade(CascadeMode.Stop)
            .InclusiveBetween(0, 99.9m).WithMessage("Degré d'alcool invalide (0 à 99,9).")
            .Must(d => decimal.Round(d, 1) == d).WithMessage("Degré d'alcool : une décimale au plus (ex. 13,5).")
            .OverridePropertyName(nameof(IProductFields.AlcoholDegree))
            .When(p => p.AlcoholDegree is not null);

        RuleFor(p => p.Vintage!.Value)
            .Must(year => year >= 1800 && year <= time.GetUtcNow().Year + 1)
            .WithMessage("Millésime invalide.")
            .OverridePropertyName(nameof(IProductFields.Vintage))
            .When(p => p.Vintage is not null);

        RuleFor(p => p.Country)
            .MaximumLength(ProductText.CountryMaxLength).WithMessage($"Le pays ne doit pas dépasser {ProductText.CountryMaxLength} caractères.");
        RuleFor(p => p.Region)
            .MaximumLength(ProductText.RegionMaxLength).WithMessage($"La région ne doit pas dépasser {ProductText.RegionMaxLength} caractères.");
        RuleFor(p => p.Brand)
            .MaximumLength(ProductText.BrandMaxLength).WithMessage($"La marque ne doit pas dépasser {ProductText.BrandMaxLength} caractères.");
        RuleFor(p => p.Grapes)
            .MaximumLength(ProductText.GrapesMaxLength).WithMessage($"Le cépage ne doit pas dépasser {ProductText.GrapesMaxLength} caractères.");

        RuleFor(p => p.Stock)
            .GreaterThanOrEqualTo(0).WithMessage("Le stock ne peut pas être négatif.")
            .LessThanOrEqualTo(1_000_000).WithMessage("Stock trop élevé.");
    }

    private static bool IsWholeAmount(decimal amount) => amount == decimal.Truncate(amount);
}

public sealed class CreateProductRequestValidator : AbstractValidator<CreateProductRequest>
{
    public CreateProductRequestValidator(ProductFieldsValidator fields, FileUrls fileUrls)
    {
        Include(fields);

        RuleFor(r => r.PhotoUrls)
            .Must(urls => urls!.Count <= Product.MaxPhotos).WithMessage($"{Product.MaxPhotos} photos maximum par produit.")
            .Must(urls => urls!.Distinct().Count() == urls!.Count).WithMessage("La même photo est envoyée deux fois.")
            .When(r => r.PhotoUrls is not null);

        RuleForEach(r => r.PhotoUrls)
            .Must(url => fileUrls.IsPublicFile(url, FileFolders.Products))
            .WithMessage("Photo invalide : envoyez l'image via l'envoi de fichier (catégorie Product).");

        RuleFor(r => r.IsActive)
            .Equal(false).When(r => r.PhotoUrls is null || r.PhotoUrls.Count == 0)
            .WithMessage("Ajoutez au moins une photo avant d'activer le produit.");
    }
}

public sealed class UpdateProductRequestValidator : AbstractValidator<UpdateProductRequest>
{
    // « Au moins une photo pour activer » dépend des photos en base : contrôlé dans le contrôleur.
    public UpdateProductRequestValidator(ProductFieldsValidator fields) => Include(fields);
}

public sealed class AddProductPhotoRequestValidator : AbstractValidator<AddProductPhotoRequest>
{
    public AddProductPhotoRequestValidator(FileUrls fileUrls)
    {
        RuleFor(r => r.Url)
            .Must(url => fileUrls.IsPublicFile(url, FileFolders.Products))
            .WithMessage("Photo invalide : envoyez l'image via l'envoi de fichier (catégorie Product).");
    }
}

public sealed class ReorderProductPhotosRequestValidator : AbstractValidator<ReorderProductPhotosRequest>
{
    public ReorderProductPhotosRequestValidator()
    {
        RuleFor(r => r.PhotoIds)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Indiquez l'ordre des photos.")
            .Must(ids => ids.Distinct().Count() == ids.Count).WithMessage("Une photo apparaît deux fois dans l'ordre.");
    }
}

public sealed class AdjustStockRequestValidator : AbstractValidator<AdjustStockRequest>
{
    public AdjustStockRequestValidator()
    {
        RuleFor(r => r.Delta)
            .NotEqual(0).WithMessage("La variation de stock ne peut pas être nulle.")
            .InclusiveBetween(-1_000_000, 1_000_000).WithMessage("Variation de stock trop grande.");
    }
}
