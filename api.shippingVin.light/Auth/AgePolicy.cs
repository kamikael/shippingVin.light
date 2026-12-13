namespace api.shippingVin.light.Auth;

/// <summary>Calcul d'âge. L'âge minimum, lui, est un paramètre de la plateforme (ISettingsService, écran A6).</summary>
public static class AgeCalculator
{
    /// <summary>Âge révolu à la date <paramref name="today"/> (un 29 février compte le 28 les années non bissextiles).</summary>
    public static int AgeOn(DateOnly dateOfBirth, DateOnly today)
    {
        var age = today.Year - dateOfBirth.Year;
        if (dateOfBirth > today.AddYears(-age))
        {
            age--;
        }

        return age;
    }
}
