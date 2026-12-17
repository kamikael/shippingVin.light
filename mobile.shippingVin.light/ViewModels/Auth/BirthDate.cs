namespace mobile.shippingVin.light.ViewModels.Auth;

/// <summary>Date de naissance saisie en trois champs (jour / mois / année), comme sur la maquette 03.</summary>
public static class BirthDate
{
    public const string Invalid = "Date de naissance invalide (ex. 14 / 03 / 1996).";

    public static bool TryParse(string? day, string? month, string? year, out DateOnly date)
    {
        date = default;
        return int.TryParse(day?.Trim(), out var d)
            && int.TryParse(month?.Trim(), out var m)
            && int.TryParse(year?.Trim(), out var y)
            && y is >= 1900 and <= 9999
            && m is >= 1 and <= 12
            && d >= 1 && d <= DateTime.DaysInMonth(y, m)
            && Assign(new DateOnly(y, m, d), out date);
    }

    private static bool Assign(DateOnly value, out DateOnly date)
    {
        date = value;
        return true;
    }
}
