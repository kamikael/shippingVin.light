using api.shippingVin.light.Cities;
using Microsoft.AspNetCore.Identity;

namespace api.shippingVin.light.Data.Identity;

/// <summary>
/// Compte utilisateur (client, magasin, livreur ou admin). Le rôle est porté par la table user_roles.
/// Téléphone : PhoneNumber d'Identity (connexion par téléphone ou e-mail).
/// </summary>
public class AppUser : IdentityUser<Guid>, IAuditable
{
    public AppUser()
    {
        Id = Guid.CreateVersion7();
        SecurityStamp = Guid.NewGuid().ToString();
    }

    public string FullName { get; set; } = string.Empty;

    /// <summary>Date de naissance déclarée à l'inscription (vérification de l'âge légal). Absente pour les comptes admin.</summary>
    public DateOnly? DateOfBirth { get; set; }

    /// <summary>Ville choisie par le client (écran 04), modifiable dans le profil. null tant qu'elle n'est pas choisie.</summary>
    public Guid? CityId { get; set; }
    public City? City { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
