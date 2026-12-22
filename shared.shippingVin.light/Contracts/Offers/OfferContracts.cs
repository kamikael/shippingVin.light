using System.Globalization;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Offers;

/// <summary>
/// Demande d'offre du magasin (« -15 % sur les champagnes »). Après validation par l'admin, elle s'affiche dans le
/// carrousel « Offres de la semaine » de l'accueil client de sa ville jusqu'à son dernier jour inclus.
/// Une offre par magasin : en envoyer une nouvelle remplace l'ancienne et repart en validation.
/// </summary>
/// <param name="Title">Accroche courte : « -15 % sur les champagnes ».</param>
/// <param name="Details">Précision facultative : « Sur tout le rayon Moët et Veuve Clicquot ».</param>
/// <param name="EndsOn">Dernier jour d'affichage (date de la ville du magasin), au plus <see cref="StoreOfferRules.MaxDays"/> jours.</param>
public sealed record SaveStoreOfferRequest(string Title, string? Details, DateOnly EndsOn);

/// <summary>Offre du magasin connecté (écran magasin « Offre de la semaine »).</summary>
/// <param name="HasOffer">false : aucune offre envoyée (les autres champs de l'offre sont null).</param>
/// <param name="Status">Où en est la demande ; null si pas d'offre.</param>
/// <param name="RejectionReason">Motif du refus de l'admin (Status = Rejected).</param>
/// <param name="IsRunning">true : validée et visible aujourd'hui par les clients.</param>
/// <param name="IsExpired">true : dernier jour passé (l'offre n'est plus visible ni validable).</param>
/// <param name="Today">Date du jour dans la ville du magasin : bornes du choix de la date de fin.</param>
/// <param name="MaxEndsOn">Dernier jour de fin possible pour une nouvelle offre.</param>
public sealed record MyStoreOfferResponse(
    bool HasOffer,
    string? Title,
    string? Details,
    DateOnly? EndsOn,
    OfferStatus? Status,
    string? RejectionReason,
    bool IsRunning,
    bool IsExpired,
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

/// <summary>Demande d'offre dans le back office (écran « Offres »).</summary>
/// <param name="SubmittedAt">Envoi (ou dernière modification) par le magasin, UTC.</param>
/// <param name="IsExpired">Dernier jour passé : ne peut plus être validée.</param>
public sealed record AdminOfferListItem(
    Guid Id,
    Guid StoreId,
    string StoreName,
    string? StoreLogoUrl,
    string CityName,
    string Title,
    string? Details,
    DateOnly EndsOn,
    OfferStatus Status,
    string? RejectionReason,
    DateTime SubmittedAt,
    DateTime? ReviewedAt,
    bool IsExpired);

/// <summary>Nombre de demandes par statut (puces de filtre de l'écran « Offres »).</summary>
public sealed record AdminOfferCounts(int All, int Pending, int Approved, int Rejected);

public sealed record AdminOffersResponse(PagedResponse<AdminOfferListItem> Page, AdminOfferCounts Counts);

/// <param name="Reason">Motif montré au magasin (obligatoire).</param>
public sealed record RejectOfferRequest(string Reason);

public static class StoreOfferRules
{
    public const int RejectionReasonMaxLength = 300;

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
