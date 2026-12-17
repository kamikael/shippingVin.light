using CommunityToolkit.Mvvm.ComponentModel;
using mobile.shippingVin.light.Services;

namespace mobile.shippingVin.light.ViewModels.Store;

/// <summary>
/// Photo de la galerie du formulaire. Soit déjà sur le produit (<see cref="PhotoId"/>), soit prise sur le téléphone
/// (<see cref="LocalPath"/>) et pas encore rattachée. L'URL obtenue à l'envoi est gardée : un nouvel essai
/// d'enregistrement ne renvoie pas les photos déjà parties.
/// </summary>
public sealed partial class ProductPhotoItem : ObservableObject
{
    private ProductPhotoItem(Guid? photoId, string? url, string? localPath)
    {
        PhotoId = photoId;
        UploadedUrl = url;
        LocalPath = localPath;
        Source = localPath is not null ? ImageSource.FromFile(localPath) : ApiImages.Source(url);
    }

    public static ProductPhotoItem Existing(Guid photoId, string url) => new(photoId, url, null);

    public static ProductPhotoItem Local(string path) => new(null, null, path);

    public ImageSource? Source { get; }

    public string? LocalPath { get; }

    /// <summary>Id de la photo sur le produit (null tant qu'elle n'y est pas rattachée).</summary>
    public Guid? PhotoId { get; set; }

    /// <summary>URL du fichier envoyé (null tant que l'envoi n'a pas réussi).</summary>
    public string? UploadedUrl { get; set; }

    public bool NeedsUpload => UploadedUrl is null;

    [ObservableProperty]
    public partial bool IsMain { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOverlay))]
    public partial bool IsUploading { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowOverlay))]
    public partial bool IsWaitingForNetwork { get; set; }

    public bool ShowOverlay => IsUploading || IsWaitingForNetwork;
}
