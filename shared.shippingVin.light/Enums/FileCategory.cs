using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Usage d'un fichier envoyé : détermine son dossier, sa visibilité et les formats acceptés.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<FileCategory>))]
public enum FileCategory
{
    /// <summary>Photo de produit. Public, image uniquement.</summary>
    Product = 1,

    /// <summary>Logo ou photo de façade d'un magasin. Public, image uniquement.</summary>
    Store = 2,

    /// <summary>Photo de profil. Public, image uniquement.</summary>
    Profile = 3,

    /// <summary>Registre du commerce, licence de vente d'alcool. Privé (admin), image ou PDF.</summary>
    StoreDocument = 4,

    /// <summary>CNI, permis de conduire, carte grise. Privé (admin), image ou PDF.</summary>
    DriverDocument = 5
}
