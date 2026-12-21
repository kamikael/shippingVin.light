using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Addresses;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit des adresses du client connecté (rôle Client).</summary>
public interface IAddressesApi
{
    /// <summary>Mes adresses : celle par défaut d'abord, puis les plus récentes.</summary>
    [Get("/" + ApiRoutes.Addresses.Base)]
    Task<IReadOnlyList<AddressResponse>> GetMineAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Ajoute une adresse. Erreurs possibles (code) : address_limit (409), city_unavailable,
    /// address_out_of_zone (position hors de la zone de livraison de la ville).
    /// </summary>
    [Post("/" + ApiRoutes.Addresses.Base)]
    Task<AddressResponse> CreateAsync([Body] SaveAddressRequest request, CancellationToken cancellationToken = default);

    [Put("/" + ApiRoutes.Addresses.ById)]
    Task<AddressResponse> UpdateAsync(Guid id, [Body] SaveAddressRequest request, CancellationToken cancellationToken = default);

    /// <summary>Supprime l'adresse. Si c'était celle par défaut, la plus récente des autres le devient.</summary>
    [Delete("/" + ApiRoutes.Addresses.ById)]
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
