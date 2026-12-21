namespace shared.shippingVin.light.Contracts.Addresses;

/// <summary>
/// Adresse enregistrée par le client (« Mes adresses », « Nouvelle adresse »). Position GPS facultative :
/// sans elle, le livreur appelle le client. Le client a toujours exactement une adresse par défaut s'il en a au moins une.
/// </summary>
/// <param name="Label">Nom : « Maison », « Bureau » ou libre.</param>
/// <param name="District">Quartier : « Akwa ».</param>
/// <param name="Street">Rue ou point de repère : « rue Joss ».</param>
/// <param name="Details">Précisions pour le livreur : « immeuble bleu, 2e étage ».</param>
/// <param name="IsDefault">
/// true : devient l'adresse par défaut (l'ancienne ne l'est plus). false sur l'adresse par défaut : ignoré
/// (pour changer, choisir une autre adresse par défaut). La première adresse est toujours par défaut.
/// </param>
public sealed record SaveAddressRequest(
    string Label,
    Guid CityId,
    string District,
    string Street,
    string? Details,
    double? Latitude,
    double? Longitude,
    bool IsDefault);

/// <summary>Adresse vue par son propriétaire.</summary>
public sealed record AddressResponse(
    Guid Id,
    string Label,
    Guid CityId,
    string CityName,
    string District,
    string Street,
    string? Details,
    double? Latitude,
    double? Longitude,
    bool IsDefault)
{
    public bool HasPosition => Latitude is not null && Longitude is not null;

    /// <summary>Repère copié sur la commande (« Akwa, rue Joss — immeuble bleu »).</summary>
    public string Landmark => AddressText.Landmark(District, Street, Details);
}

/// <summary>Textes d'une adresse, identiques dans l'API et dans l'app.</summary>
public static class AddressText
{
    public const int LabelMaxLength = 40;
    public const int DistrictMaxLength = 60;
    public const int StreetMaxLength = 100;
    public const int DetailsMaxLength = 80;

    /// <summary>Adresses par client.</summary>
    public const int MaxPerClient = 10;

    /// <summary>« Akwa, rue Joss — immeuble bleu » : tient toujours dans le repère d'une commande (250 caractères).</summary>
    public static string Landmark(string district, string street, string? details)
    {
        var place = $"{district.Trim()}, {street.Trim()}";
        return string.IsNullOrWhiteSpace(details) ? place : $"{place} — {details.Trim()}";
    }
}
