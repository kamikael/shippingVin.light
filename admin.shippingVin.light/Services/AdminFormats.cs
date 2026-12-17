using System.Globalization;

namespace admin.shippingVin.light.Services;

/// <summary>Dates affichées à l'admin, à l'heure du Cameroun (UTC+1, pas d'heure d'été).</summary>
public static class AdminFormats
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly TimeSpan CameroonOffset = TimeSpan.FromHours(1);

    private static DateTimeOffset Local(DateTime utc) =>
        new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToOffset(CameroonOffset);

    /// <summary>« 10 déc. »</summary>
    public static string ShortDate(DateTime utc) => Local(utc).ToString("d MMM", French);

    /// <summary>« 10 déc. 2026 à 14:05 »</summary>
    public static string DateAndTime(DateTime utc) => Local(utc).ToString("d MMM yyyy 'à' HH:mm", French);

    /// <summary>Initiales du nom (« La Bodega Bastos » → « LB »).</summary>
    public static string Initials(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => char.IsLetterOrDigit(w[0]))
            .ToList();
        return words.Count switch
        {
            0 => "?",
            1 => words[0][..Math.Min(2, words[0].Length)].ToUpperInvariant(),
            _ => $"{char.ToUpperInvariant(words[0][0])}{char.ToUpperInvariant(words[1][0])}",
        };
    }
}
