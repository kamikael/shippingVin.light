using mobile.shippingVin.light.Services.Auth;

namespace mobile.shippingVin.light.Services.Catalog;

/// <summary>
/// Ville parcourue sur l'accueil quand le client regarde les boutiques d'une autre ville que sa ville par défaut.
/// En mémoire seulement : au prochain lancement, l'accueil revient à la ville par défaut (qui ne change que dans le Profil).
/// </summary>
public sealed class BrowseCityState : ISignOutCleanup
{
    public Guid? CityId { get; private set; }

    public string? CityName { get; private set; }

    public void Browse(Guid cityId, string cityName) => (CityId, CityName) = (cityId, cityName);

    /// <summary>Retour à la ville par défaut.</summary>
    public void Clear() => (CityId, CityName) = (null, null);

    public Task CleanAsync()
    {
        Clear();
        return Task.CompletedTask;
    }
}
