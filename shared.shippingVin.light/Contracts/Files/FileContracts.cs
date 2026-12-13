namespace shared.shippingVin.light.Contracts.Files;

/// <param name="Url">
/// URL du fichier, à enregistrer sur l'entité (produit, magasin…).
/// Fichier public : lisible directement. Document privé : /api/v1/files/private/{id}, réservé aux admins.
/// </param>
public sealed record FileUploadResponse(string Url);
