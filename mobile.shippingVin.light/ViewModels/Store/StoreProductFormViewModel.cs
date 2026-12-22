using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Photos;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Products;

namespace mobile.shippingVin.light.ViewModels.Store;

/// <summary>
/// MagProduitForm : création ou modification d'un produit (route « store-product-form?id=… »).
/// Les changements de photos (ajout, retrait, ordre) ne partent qu'à l'enregistrement.
/// </summary>
public sealed partial class StoreProductFormViewModel(
    IStoreProductsApi products,
    IReferenceDataApi referenceData,
    IPhotoPicker photoPicker,
    IPhotoUploader uploader,
    TimeProvider time,
    IApiErrorPresenter errors,
    ILogger<StoreProductFormViewModel> logger) : ViewModelBase(errors), IQueryAttributable
{
    public const int MaxPhotos = 6;

    private readonly IApiErrorPresenter _errors = errors;
    private readonly List<Guid> _removedPhotoIds = [];
    private CancellationTokenSource? _saveCts;
    private Guid? _productId;
    private bool _loaded;

    /// <summary>Stock lu au chargement : on n'envoie que la différence saisie (des ventes ont pu passer entre-temps).</summary>
    private int _loadedStock;

    public ObservableCollection<ProductPhotoItem> Photos { get; } = [];

    public ObservableCollection<CategoryResponse> Categories { get; } = [];

    [ObservableProperty] public partial string Title { get; set; } = "Nouveau produit";

    // ---------- Champs ----------
    [ObservableProperty] public partial string? Name { get; set; }
    [ObservableProperty] public partial CategoryResponse? Category { get; set; }
    [ObservableProperty] public partial string? Description { get; set; }
    [ObservableProperty] public partial string? Price { get; set; }
    [ObservableProperty] public partial string? PromoPrice { get; set; }
    [ObservableProperty] public partial string? Volume { get; set; }
    [ObservableProperty] public partial string? Degree { get; set; }
    [ObservableProperty] public partial string? Vintage { get; set; }
    [ObservableProperty] public partial string? Country { get; set; }
    [ObservableProperty] public partial string? Region { get; set; }
    [ObservableProperty] public partial string? Brand { get; set; }
    [ObservableProperty] public partial string? Grapes { get; set; }
    [ObservableProperty] public partial string? Stock { get; set; } = "0";
    [ObservableProperty] public partial bool IsActive { get; set; } = true;

    // ---------- Erreurs sous chaque champ ----------
    [ObservableProperty] public partial string? PhotosError { get; set; }
    [ObservableProperty] public partial string? NameError { get; set; }
    [ObservableProperty] public partial string? CategoryError { get; set; }
    [ObservableProperty] public partial string? DescriptionError { get; set; }
    [ObservableProperty] public partial string? PriceError { get; set; }
    [ObservableProperty] public partial string? PromoPriceError { get; set; }
    [ObservableProperty] public partial string? VolumeError { get; set; }
    [ObservableProperty] public partial string? DegreeError { get; set; }
    [ObservableProperty] public partial string? VintageError { get; set; }
    [ObservableProperty] public partial string? CountryError { get; set; }
    [ObservableProperty] public partial string? RegionError { get; set; }
    [ObservableProperty] public partial string? BrandError { get; set; }
    [ObservableProperty] public partial string? GrapesError { get; set; }
    [ObservableProperty] public partial string? StockError { get; set; }

    // ---------- Enregistrement ----------
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    [ObservableProperty] public partial string? SaveStatus { get; set; }

    /// <summary>Avancement de l'envoi des photos (0 à 1).</summary>
    [ObservableProperty] public partial double UploadProgress { get; set; }

    [ObservableProperty] public partial bool IsUploadingPhotos { get; set; }

    public bool CanEdit => !IsSaving;

    public string PhotoCountText => $"{Photos.Count} sur {MaxPhotos} maximum";

    public bool CanAddPhoto => Photos.Count < MaxPhotos;

    public bool IsEditing => _productId is not null;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("id", out var raw) && Guid.TryParse(raw?.ToString(), out var id))
        {
            _productId = id;
            Title = "Modifier le produit";
        }
    }

    // ---------- Chargement ----------

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_loaded)
        {
            return;
        }

        var categories = await RunAsync(() => referenceData.GetCategoriesAsync());
        if (categories is null)
        {
            return;
        }

        Categories.Clear();
        foreach (var category in categories)
        {
            Categories.Add(category);
        }

        if (_productId is { } id)
        {
            var product = await RunAsync(() => products.GetProductAsync(id));
            if (product is null)
            {
                return;
            }

            Fill(product);
        }

        _loaded = true;
    }

    private void Fill(StoreProductResponse product)
    {
        Name = product.Name;
        Category = Categories.FirstOrDefault(c => c.Id == product.CategoryId);
        Description = product.Description;
        Price = Formats.Thousands(product.Price);
        PromoPrice = product.PromoPrice is { } promo ? Formats.Thousands(promo) : null;
        Volume = product.VolumeCl?.ToString();
        Degree = product.AlcoholDegree is { } degree ? Formats.Degree(degree) : null;
        Vintage = product.Vintage?.ToString();
        Country = product.Country;
        Region = product.Region;
        Brand = product.Brand;
        Grapes = product.Grapes;
        Stock = product.Stock.ToString();
        _loadedStock = product.Stock;
        IsActive = product.IsActive;

        Photos.Clear();
        foreach (var photo in product.Photos.OrderBy(p => p.SortOrder))
        {
            Photos.Add(ProductPhotoItem.Existing(photo.Id, photo.Url));
        }

        PhotosChanged();
    }

    // ---------- Galerie ----------

    [RelayCommand]
    private async Task AddPhotoAsync()
    {
        if (!CanAddPhoto || IsSaving)
        {
            return;
        }

        const string camera = "Prendre une photo";
        const string gallery = "Choisir dans la galerie";
        var choices = photoPicker.CanCapture ? new[] { camera, gallery } : [gallery];
        var choice = await Shell.Current.DisplayActionSheetAsync("Ajouter une photo", "Annuler", null, choices);

        try
        {
            IReadOnlyList<PickedPhoto> picked = choice switch
            {
                camera => await photoPicker.CaptureAsync() is { } photo ? [photo] : [],
                gallery => await photoPicker.PickAsync(MaxPhotos - Photos.Count),
                _ => [],
            };

            foreach (var photo in picked.Take(MaxPhotos - Photos.Count))
            {
                Photos.Add(ProductPhotoItem.Local(photo.FilePath));
            }
        }
        catch (PhotoAccessException ex)
        {
            await Shell.Current.DisplayAlertAsync("Photos", ex.Message, "OK");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ajout de photo impossible.");
            await Shell.Current.DisplayAlertAsync("Photos", "Cette photo n'a pas pu être ajoutée. Essayez-en une autre.", "OK");
        }

        PhotosChanged();
    }

    /// <summary>Appui sur une photo : principale, déplacer, retirer.</summary>
    [RelayCommand]
    private async Task PhotoActionsAsync(ProductPhotoItem photo)
    {
        if (IsSaving)
        {
            return;
        }

        const string main = "Mettre en principale";
        const string left = "Déplacer vers la gauche";
        const string right = "Déplacer vers la droite";
        const string remove = "Retirer la photo";

        var index = Photos.IndexOf(photo);
        var actions = new List<string>();
        if (index > 0)
        {
            actions.Add(main);
            actions.Add(left);
        }

        if (index < Photos.Count - 1)
        {
            actions.Add(right);
        }

        var choice = await Shell.Current.DisplayActionSheetAsync("Photo", "Annuler", remove, actions.ToArray());
        switch (choice)
        {
            case main:
                Photos.Move(index, 0);
                break;
            case left:
                Photos.Move(index, index - 1);
                break;
            case right:
                Photos.Move(index, index + 1);
                break;
            case remove:
                RemovePhoto(photo);
                break;
        }

        PhotosChanged();
    }

    [RelayCommand]
    private void RemovePhoto(ProductPhotoItem photo)
    {
        if (IsSaving || !Photos.Remove(photo))
        {
            return;
        }

        if (photo.PhotoId is { } id)
        {
            _removedPhotoIds.Add(id);
        }

        PhotosChanged();
    }

    /// <summary>À appeler après tout changement de la galerie (y compris un glisser-déposer).</summary>
    public void PhotosChanged()
    {
        for (var i = 0; i < Photos.Count; i++)
        {
            Photos[i].IsMain = i == 0;
        }

        if (Photos.Count > 0)
        {
            PhotosError = null;
        }

        OnPropertyChanged(nameof(PhotoCountText));
        OnPropertyChanged(nameof(CanAddPhoto));
    }

    // ---------- Validation ----------

    private sealed record Values(
        string Name, Guid CategoryId, string? Description, decimal Price, decimal? PromoPrice,
        int? VolumeCl, decimal? AlcoholDegree, int? Vintage, string? Country,
        string? Region, string? Brand, string? Grapes, int Stock);

    /// <summary>Mêmes règles que l'API, affichées sous chaque champ. null si un champ est invalide.</summary>
    private Values? Validate()
    {
        PhotosError = Photos.Count == 0 ? "Ajoutez au moins une photo du produit." : null;

        var name = Name?.Trim() ?? "";
        NameError = name.Length == 0 ? "Le nom du produit est obligatoire."
            : name.Length > 150 ? "Le nom ne doit pas dépasser 150 caractères." : null;

        CategoryError = Category is null ? "Choisissez une catégorie." : null;

        var description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim();
        DescriptionError = description?.Length > 2000 ? "La description ne doit pas dépasser 2000 caractères." : null;

        decimal price = 0;
        PriceError = string.IsNullOrWhiteSpace(Price) ? "Le prix est obligatoire."
            : !Formats.TryParseDecimal(Price, out price) ? "Prix invalide (ex. 6 800)."
            : price <= 0 ? "Le prix doit être supérieur à 0."
            : price != decimal.Truncate(price) ? "Le prix est en FCFA, sans décimales."
            : price >= 10_000_000_000m ? "Prix trop élevé." : null;

        decimal? promo = null;
        PromoPriceError = null;
        if (!string.IsNullOrWhiteSpace(PromoPrice))
        {
            PromoPriceError = !Formats.TryParseDecimal(PromoPrice, out var p) ? "Prix promo invalide (ex. 5 500)."
                : p <= 0 ? "Le prix promo doit être supérieur à 0."
                : p != decimal.Truncate(p) ? "Le prix promo est en FCFA, sans décimales."
                : PriceError is null && p >= price ? "Le prix promo doit être inférieur au prix." : null;
            promo = p;
        }

        int? volume = null;
        VolumeError = null;
        if (!string.IsNullOrWhiteSpace(Volume))
        {
            VolumeError = Formats.TryParseInt(Volume, out var v) && v is >= 1 and <= 10_000 ? null : "Volume invalide (en cl, ex. 75).";
            volume = v;
        }

        decimal? degree = null;
        DegreeError = null;
        if (!string.IsNullOrWhiteSpace(Degree))
        {
            DegreeError = !Formats.TryParseDecimal(Degree, out var d) || d is < 0 or > 99.9m ? "Degré d'alcool invalide (0 à 99,9)."
                : decimal.Round(d, 1) != d ? "Degré d'alcool : une décimale au plus (ex. 13,5)." : null;
            degree = d;
        }

        int? vintage = null;
        VintageError = null;
        if (!string.IsNullOrWhiteSpace(Vintage))
        {
            var maxYear = time.GetLocalNow().Year + 1;
            VintageError = Formats.TryParseInt(Vintage, out var y) && y >= 1800 && y <= maxYear ? null : "Millésime invalide (ex. 2019).";
            vintage = y;
        }

        var country = string.IsNullOrWhiteSpace(Country) ? null : Country.Trim();
        CountryError = country?.Length > ProductText.CountryMaxLength ? $"Le pays ne doit pas dépasser {ProductText.CountryMaxLength} caractères." : null;

        var region = string.IsNullOrWhiteSpace(Region) ? null : Region.Trim();
        RegionError = region?.Length > ProductText.RegionMaxLength ? $"La région ne doit pas dépasser {ProductText.RegionMaxLength} caractères." : null;
        var brand = string.IsNullOrWhiteSpace(Brand) ? null : Brand.Trim();
        BrandError = brand?.Length > ProductText.BrandMaxLength ? $"La marque ne doit pas dépasser {ProductText.BrandMaxLength} caractères." : null;
        var grapes = string.IsNullOrWhiteSpace(Grapes) ? null : Grapes.Trim();
        GrapesError = grapes?.Length > ProductText.GrapesMaxLength ? $"Le cépage ne doit pas dépasser {ProductText.GrapesMaxLength} caractères." : null;

        var stock = 0;
        StockError = string.IsNullOrWhiteSpace(Stock) ? "Indiquez le stock (0 si épuisé)."
            : !Formats.TryParseInt(Stock, out stock) || stock < 0 ? "Le stock doit être un nombre positif."
            : stock > 1_000_000 ? "Stock trop élevé." : null;

        var hasError = new[]
        {
            PhotosError, NameError, CategoryError, DescriptionError, PriceError, PromoPriceError,
            VolumeError, DegreeError, VintageError, CountryError, RegionError, BrandError, GrapesError, StockError,
        }.Any(e => e is not null);

        return hasError
            ? null
            : new Values(name, Category!.Id, description, price, promo, volume, degree, vintage, country, region, brand, grapes, stock);
    }

    /// <summary>Erreurs renvoyées par l'API (400), placées sous le champ concerné.</summary>
    private bool ShowServerFieldErrors(Exception ex)
    {
        var fields = ApiErrors.FieldErrors(ex);
        if (fields.Count == 0)
        {
            return false;
        }

        string? Get(string key) => fields.TryGetValue(key, out var message) ? message : null;
        NameError = Get(nameof(IProductFields.Name));
        CategoryError = Get(nameof(IProductFields.CategoryId));
        DescriptionError = Get(nameof(IProductFields.Description));
        PriceError = Get(nameof(IProductFields.Price));
        PromoPriceError = Get(nameof(IProductFields.PromoPrice));
        VolumeError = Get(nameof(IProductFields.VolumeCl));
        DegreeError = Get(nameof(IProductFields.AlcoholDegree));
        VintageError = Get(nameof(IProductFields.Vintage));
        CountryError = Get(nameof(IProductFields.Country));
        RegionError = Get(nameof(IProductFields.Region));
        BrandError = Get(nameof(IProductFields.Brand));
        GrapesError = Get(nameof(IProductFields.Grapes));
        StockError = Get(nameof(IProductFields.Stock));
        PhotosError = Get(nameof(IProductFields.IsActive))
            ?? fields.FirstOrDefault(f => f.Key.StartsWith(nameof(CreateProductRequest.PhotoUrls), StringComparison.OrdinalIgnoreCase)).Value;
        return true;
    }

    // ---------- Enregistrement ----------

    private bool CanSave() => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        var values = Validate();
        if (values is null)
        {
            await Toast.Make("Corrigez les champs signalés en rouge.", ToastDuration.Long).Show();
            return;
        }

        IsSaving = true;
        _saveCts = new CancellationTokenSource();
        var ct = _saveCts.Token;
        try
        {
            await UploadNewPhotosAsync(ct);

            SaveStatus = "Enregistrement du produit…";
            if (_productId is null)
            {
                await CreateAsync(values, ct);
            }
            else
            {
                await UpdateAsync(_productId.Value, values, ct);
            }

            SaveStatus = null;
            await Toast.Make(IsEditing ? "Produit enregistré." : "Produit créé.").Show();
            await Shell.Current.GoToAsync("..");
        }
        catch (Exception ex) when (ApiErrors.IsCancellation(ex))
        {
            SaveStatus = null;
        }
        catch (Exception ex)
        {
            SaveStatus = null;
            if (!ShowServerFieldErrors(ex))
            {
                if (await _errors.ShowAsync(ex) is null)
                {
                    logger.LogError(ex, "Enregistrement du produit impossible.");
                    await Shell.Current.DisplayAlertAsync("Produit", "L'enregistrement a échoué. Réessayez.", "OK");
                }
            }
        }
        finally
        {
            foreach (var photo in Photos)
            {
                photo.IsUploading = false;
                photo.IsWaitingForNetwork = false;
            }

            IsUploadingPhotos = false;
            IsSaving = false;
            _saveCts?.Dispose();
            _saveCts = null;
        }
    }

    /// <summary>Annule un enregistrement en cours (ex. bloqué en attente de réseau). Les photos déjà envoyées sont gardées.</summary>
    [RelayCommand]
    private void CancelSave() => _saveCts?.Cancel();

    /// <summary>Envoie, une par une, les photos prises sur le téléphone ; reprend seul si le réseau coupe.</summary>
    private async Task UploadNewPhotosAsync(CancellationToken ct)
    {
        var pending = Photos.Where(p => p.NeedsUpload).ToList();
        if (pending.Count == 0)
        {
            return;
        }

        IsUploadingPhotos = true;
        for (var i = 0; i < pending.Count; i++)
        {
            var photo = pending[i];
            var label = $"Envoi de la photo {i + 1} sur {pending.Count}…";
            SaveStatus = label;
            UploadProgress = (double)i / pending.Count;
            photo.IsUploading = true;

            photo.UploadedUrl = await uploader.UploadAsync(
                photo.LocalPath!,
                waiting => MainThread.BeginInvokeOnMainThread(() =>
                {
                    photo.IsWaitingForNetwork = waiting;
                    SaveStatus = waiting ? "Pas de réseau : l'envoi reprendra dès son retour…" : label;
                }),
                ct);

            photo.IsUploading = false;
            UploadProgress = (double)(i + 1) / pending.Count;
        }

        IsUploadingPhotos = false;
    }

    private async Task CreateAsync(Values v, CancellationToken ct)
    {
        var request = new CreateProductRequest(
            v.Name, v.CategoryId, v.Description, v.Price, v.PromoPrice, v.VolumeCl, v.AlcoholDegree, v.Vintage, v.Country,
            v.Region, v.Brand, v.Grapes, v.Stock, IsActive, Photos.Select(p => p.UploadedUrl!).ToList());

        var created = await products.CreateProductAsync(request, ct);

        // Si la suite échoue, un nouvel essai passera par la modification, sans recréer le produit.
        _productId = created.Id;
        _loadedStock = created.Stock;
        AttachIds(created);
    }

    private async Task UpdateAsync(Guid id, Values v, CancellationToken ct)
    {
        // 1. Nouvelles photos d'abord : un produit visible ne se retrouve jamais sans photo.
        foreach (var photo in Photos.Where(p => p.PhotoId is null))
        {
            AttachIds(await products.AddPhotoAsync(id, new AddProductPhotoRequest(photo.UploadedUrl!), ct));
        }

        // 2. Photos retirées.
        foreach (var photoId in _removedPhotoIds.ToList())
        {
            try
            {
                await products.DeletePhotoAsync(id, photoId, ct);
            }
            catch (Refit.ApiException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                // Déjà supprimée (essai précédent) : rien à faire.
            }

            _removedPhotoIds.Remove(photoId);
        }

        // 3. Champs. Stock : on applique la différence saisie au stock actuel du serveur.
        var current = await products.GetProductAsync(id, ct);
        var stock = Math.Max(0, current.Stock + (v.Stock - _loadedStock));
        var updated = await products.UpdateProductAsync(id, new UpdateProductRequest(
            v.Name, v.CategoryId, v.Description, v.Price, v.PromoPrice, v.VolumeCl, v.AlcoholDegree, v.Vintage, v.Country,
            v.Region, v.Brand, v.Grapes, stock, IsActive), ct);
        _loadedStock = updated.Stock;

        // 4. Ordre choisi (la 1re = principale).
        var order = Photos.Select(p => p.PhotoId!.Value).ToList();
        if (!order.SequenceEqual(updated.Photos.OrderBy(p => p.SortOrder).Select(p => p.Id)))
        {
            await products.ReorderPhotosAsync(id, new ReorderProductPhotosRequest(order), ct);
        }
    }

    /// <summary>Associe à chaque photo locale son id sur le produit (même URL).</summary>
    private void AttachIds(StoreProductResponse product)
    {
        foreach (var photo in Photos.Where(p => p.PhotoId is null && p.UploadedUrl is not null))
        {
            photo.PhotoId = product.Photos.FirstOrDefault(p => p.Url == photo.UploadedUrl)?.Id;
        }
    }
}
