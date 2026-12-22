using System.Globalization;

namespace shared.shippingVin.light.Contracts.Stores;

/// <summary>
/// Badge d'ouverture des cartes magasin (écran 05) : « Ouvert · ferme à 22 h », « Fermé · ouvre à 9 h »,
/// « Fermé · ouvre demain à 9 h », « Fermé · ouvre lundi à 9 h 30 », « Fermé ».
/// Les heures de l'API sont dans le fuseau de la ville (DateTimeOffset avec son décalage) : on les affiche telles
/// quelles, jamais converties à l'heure du téléphone. « Aujourd'hui / demain » se juge aussi à l'heure de la ville.
/// </summary>
public static class StoreOpenStatusText
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    public static string Format(StoreOpenStatus status, DateTimeOffset now)
    {
        if (status.IsOpenNow)
        {
            return status.ClosesAt is { } closes ? $"Ouvert · ferme à {Hour(closes)}" : "Ouvert";
        }

        if (status.NextOpeningAt is not { } next)
        {
            return "Fermé"; // fermeture temporaire du magasin, ou aucun horaire dans les 7 jours
        }

        var today = now.ToOffset(next.Offset).Date;
        var day = (next.Date - today).Days switch
        {
            <= 0 => "",
            1 => "demain ",
            _ => next.ToString("dddd ", French),
        };
        return $"Fermé · ouvre {day}à {Hour(next)}";
    }

    /// <summary>« 22 h », « 9 h 30 ».</summary>
    public static string Hour(DateTimeOffset time) =>
        time.Minute == 0 ? $"{time.Hour} h" : $"{time.Hour} h {time.Minute:00}";
}
