using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Addresses;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Addresses;

/// <summary>
/// Adresses enregistrées du client. Règle « une seule adresse par défaut » : la première l'est d'office ; en choisir
/// une autre retire l'ancienne (dans la même transaction) ; supprimer celle par défaut passe la main à la plus récente.
/// </summary>
public sealed class AddressService(AppDbContext db)
{
    public async Task<IReadOnlyList<AddressResponse>> ListAsync(Guid clientId, CancellationToken cancellationToken) =>
        await db.ClientAddresses.AsNoTracking()
            .Where(a => a.ClientId == clientId)
            .OrderByDescending(a => a.IsDefault).ThenByDescending(a => a.CreatedAt)
            .Select(a => ToResponse(a, a.City.Name))
            .ToListAsync(cancellationToken);

    public Task<AddressResponse> CreateAsync(Guid clientId, SaveAddressRequest request, CancellationToken cancellationToken) =>
        InTransactionAsync(async () =>
        {
            var count = await db.ClientAddresses.CountAsync(a => a.ClientId == clientId, cancellationToken);
            if (count >= AddressText.MaxPerClient)
            {
                throw ApiException.Conflict(
                    $"Vous avez déjà {AddressText.MaxPerClient} adresses. Supprimez-en une pour en ajouter une autre.", "address_limit");
            }

            var city = await LoadCityAsync(request, cancellationToken);
            var address = new ClientAddress { ClientId = clientId };
            Apply(address, city, request);

            if (request.IsDefault || count == 0)
            {
                await ClearDefaultAsync(clientId, cancellationToken);
                address.IsDefault = true;
            }

            db.ClientAddresses.Add(address);
            await db.SaveChangesAsync(cancellationToken);
            return ToResponse(address, city.Name);
        }, cancellationToken);

    public Task<AddressResponse> UpdateAsync(Guid clientId, Guid id, SaveAddressRequest request, CancellationToken cancellationToken) =>
        InTransactionAsync(async () =>
        {
            var address = await LoadMineAsync(clientId, id, cancellationToken);
            var city = await LoadCityAsync(request, cancellationToken);
            Apply(address, city, request);

            // false sur l'adresse par défaut : ignoré (il en faut toujours une).
            if (request.IsDefault && !address.IsDefault)
            {
                await ClearDefaultAsync(clientId, cancellationToken);
                address.IsDefault = true;
            }

            await db.SaveChangesAsync(cancellationToken);
            return ToResponse(address, city.Name);
        }, cancellationToken);

    public Task DeleteAsync(Guid clientId, Guid id, CancellationToken cancellationToken) =>
        InTransactionAsync(async () =>
        {
            var address = await LoadMineAsync(clientId, id, cancellationToken);
            db.ClientAddresses.Remove(address);
            await db.SaveChangesAsync(cancellationToken);

            if (address.IsDefault)
            {
                // Enregistrée après la suppression : l'index « une seule par défaut » n'est jamais violé.
                var next = await db.ClientAddresses
                    .Where(a => a.ClientId == clientId)
                    .OrderByDescending(a => a.UpdatedAt)
                    .FirstOrDefaultAsync(cancellationToken);
                if (next is not null)
                {
                    next.IsDefault = true;
                    await db.SaveChangesAsync(cancellationToken);
                }
            }

            return true;
        }, cancellationToken);

    private async Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var result = await work();
            await transaction.CommitAsync(cancellationToken);
            return result;
        });
    }

    private async Task<ClientAddress> LoadMineAsync(Guid clientId, Guid id, CancellationToken cancellationToken) =>
        await db.ClientAddresses.SingleOrDefaultAsync(a => a.Id == id && a.ClientId == clientId, cancellationToken)
        ?? throw ApiException.NotFound("Adresse introuvable.", "address_not_found");

    private async Task<City> LoadCityAsync(SaveAddressRequest request, CancellationToken cancellationToken)
    {
        var city = await db.Cities.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == request.CityId && c.Status == CityStatus.Active, cancellationToken)
            ?? throw ApiException.BadRequest("Cette ville n'est pas desservie. Choisissez une autre ville.", "city_unavailable");

        if (request is { Latitude: { } lat, Longitude: { } lng } && !city.ContainsPosition(lat, lng))
        {
            throw ApiException.BadRequest(
                $"Cette position est hors de la zone de livraison de {city.Name}. Vérifiez la ville ou enregistrez l'adresse sans position.",
                "address_out_of_zone");
        }

        return city;
    }

    /// <summary>Retire « par défaut » aux autres adresses, avant d'en marquer une (index unique filtré).</summary>
    private Task ClearDefaultAsync(Guid clientId, CancellationToken cancellationToken) =>
        db.ClientAddresses
            .Where(a => a.ClientId == clientId && a.IsDefault)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.IsDefault, false), cancellationToken);

    private static void Apply(ClientAddress address, City city, SaveAddressRequest request)
    {
        address.Label = request.Label.Trim();
        address.CityId = city.Id;
        address.District = request.District.Trim();
        address.Street = request.Street.Trim();
        address.Details = string.IsNullOrWhiteSpace(request.Details) ? null : request.Details.Trim();
        address.Latitude = request.Latitude;
        address.Longitude = request.Longitude;
    }

    private static AddressResponse ToResponse(ClientAddress a, string cityName) => new(
        a.Id, a.Label, a.CityId, cityName, a.District, a.Street, a.Details, a.Latitude, a.Longitude, a.IsDefault);
}
