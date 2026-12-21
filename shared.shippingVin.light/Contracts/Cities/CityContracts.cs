using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Cities;

/// <summary>Ville active, telle que la voit l'app (écran 04).</summary>
/// <param name="DeliveryFee">Frais de livraison en FCFA (entier).</param>
/// <param name="Latitude">Centre de la ville, pour la carte.</param>
/// <param name="DeliveryRadiusKm">Zone de livraison : cercle de ce rayon autour du centre.</param>
public sealed record CityResponse(Guid Id, string Name, string CountryCode, decimal DeliveryFee, double Latitude, double Longitude, int DeliveryRadiusKm);

/// <summary>Ville vue par l'admin (écran A6), tous statuts confondus.</summary>
/// <param name="DriversCount">Livreurs de la ville ; null tant que les livreurs n'existent pas (affiché « — »).</param>
public sealed record AdminCityResponse(
    Guid Id,
    string Name,
    string CountryCode,
    string TimeZoneId,
    decimal DeliveryFee,
    CityStatus Status,
    double Latitude,
    double Longitude,
    int DeliveryRadiusKm,
    int StoresCount,
    int? DriversCount);

/// <summary>Création ou modification d'une ville.</summary>
/// <param name="DeliveryFee">FCFA, sans décimales.</param>
/// <param name="CountryCode">ISO 3166-1 alpha-2 ; null = « CM ».</param>
/// <param name="TimeZoneId">Fuseau IANA ; null = « Africa/Douala ».</param>
/// <param name="DeliveryRadiusKm">Rayon de la zone de livraison autour du centre (1 à 100 km).</param>
public sealed record SaveCityRequest(
    string Name,
    decimal DeliveryFee,
    CityStatus Status,
    double Latitude,
    double Longitude,
    int DeliveryRadiusKm,
    string? CountryCode = null,
    string? TimeZoneId = null);
