using api.shippingVin.light.Auth;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Storage;

namespace api.shippingVin.light.Storage;

/// <summary>Règles par catégorie : dossier, PDF accepté ou non, rôles autorisés à envoyer (vide = tout utilisateur connecté).</summary>
public sealed record FileCategoryPolicy(string Folder, bool AllowPdf, string[] UploadRoles)
{
    public static FileCategoryPolicy For(FileCategory category) => category switch
    {
        FileCategory.Product => new(FileFolders.Products, false, [AppRoles.Store, AppRoles.Admin]),
        FileCategory.Store => new(FileFolders.Stores, false, [AppRoles.Store, AppRoles.Admin]),
        FileCategory.Profile => new(FileFolders.Profiles, false, []),
        FileCategory.StoreDocument => new(FileFolders.Private, true, [AppRoles.Store, AppRoles.Admin]),
        FileCategory.DriverDocument => new(FileFolders.Private, true, [AppRoles.Driver, AppRoles.Admin]),
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, null)
    };
}
