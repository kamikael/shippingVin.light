using System.Globalization;

namespace shared.shippingVin.light.Contracts.Offers;

/// <summary>
/// Offre créée par le magasin (« -15 % sur les champagnes »), affichée dans le carrousel « Offres de la semaine »
/// de l'accueil client de sa ville jusqu'à son dernier jour inclus. Une offre par magasin : en enregistrer une
/// nouvelle remplace l'ancienne.
/// </summary>
/// <param name="Title">Accroche courte : « -15 % sur les champagnes ».</param>
/// <param name="Details">Précision facultative : « Sur tout le rayon Moët et Veuve Clicquot ».</param>
/// <param name="EndsOn">Dernier jour d'affichage (date de la ville du magasin), au plus <see cref="StoreOfferRules.MaxDays"/> jours.</param>
public sealed record SaveStoreOfferRequest(string Title, string? Details, DateOnly EndsOn);

/// <summary>Offre du magasin connecté (écran magasin « Mon offre de la semaine »).</summary>
/// <param name="HasOffer">false : aucune offre enregistrée (les autres champs de l'offre sont null).</param>
/// <param name="IsRunning">true : visible aujourd'hui par les clients ; false : terminée (dernier jour passé).</param>
/// <param name="Today">Date du jour dans la ville du magasin : bornes du choix de la date de fin.</param>
/// <param name="MaxEndsOn">Dernier jour de fin possible pour une nouvelle offre.</param>
public sealed record MyStoreOfferResponse(
    bool HasOffer,
    string? Title,
    string? Details,
    DateOnly? EndsOn,
    bool IsRunning,
    DateOnly Today,
    DateOnly MaxEndsOn);

/// <summary>Carte du carrousel « Offres de la semaine » (accueil client) : un appui ouvre le magasin.</summary>
/// <param name="EndsText">« Jusqu'au 31 décembre », « Dernier jour aujourd'hui »… calculé à la date de la ville.</param>
public sealed record StoreOfferCard(
    Guid StoreId,
    string StoreName,
    string? StoreLogoUrl,
    string Title,
    string? Details,
    DateOnly EndsOn,
    string EndsText);

public static class StoreOfferRules
{
    public const int TitleMaxLength = 60;
    public const int DetailsMaxLength = 80;

    /// <summary>Durée maximale d'une offre, aujourd'hui compris : une offre « de la semaine » reste courte.</summary>
    public const int MaxDays = 14;

    /// <summary>Nombre maximal d'offres dans le carrousel de l'accueil.</summary>
    public const int MaxOnHome = 10;

    public static DateOnly MaxEndsOn(DateOnly today) => today.AddDays(MaxDays - 1);

    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    /// <summary>« Dernier jour aujourd'hui », « Jusqu'à demain », « Jusqu'au 31 décembre ».</summary>
    public static string EndsText(DateOnly endsOn, DateOnly today) =>
        endsOn == today ? "Dernier jour aujourd'hui"
        : endsOn == today.AddDays(1) ? "Jusqu'à demain"
        : endsOn.Day == 1 ? $"Jusqu'au 1er {endsOn.ToString("MMMM", French)}"
        : $"Jusqu'au {endsOn.Day} {endsOn.ToString("MMMM", French)}";
}
