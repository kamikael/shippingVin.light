using mobile.shippingVin.light.Resources.Styles;

namespace mobile.shippingVin.light.Services.Theme;

/// <summary>Apparence choisie dans le Profil (« Clair » / « Sombre »).</summary>
public enum AppThemeChoice
{
    Light = 1,
    Dark = 2,
}

/// <summary>
/// Thème clair / sombre choisi par l'utilisateur (Profil › Apparence), mémorisé sur le téléphone et appliqué au démarrage.
/// Remplace la palette (<see cref="LightColors"/> ou <see cref="DarkColors"/>, mêmes clés) puis recrée les styles pour
/// qu'ils reprennent ces couleurs ; les éléments natifs (alertes, claviers, sélecteurs) suivent UserAppTheme. Les pages
/// déjà affichées gardent l'ancien thème : l'app recrée l'espace courant après un changement (AppNavigator).
/// </summary>
public sealed class ThemeService(IPreferences preferences)
{
    private const string PreferenceKey = "app.theme";

    public AppThemeChoice Current =>
        preferences.Get(PreferenceKey, (int)AppThemeChoice.Light) == (int)AppThemeChoice.Dark ? AppThemeChoice.Dark : AppThemeChoice.Light;

    /// <summary>Au démarrage, avant la première page.</summary>
    public void ApplySaved() => Apply(Current);

    /// <summary>Enregistre et applique le choix ; false si c'était déjà le thème actuel.</summary>
    public bool Set(AppThemeChoice choice)
    {
        if (choice == Current)
        {
            return false;
        }

        preferences.Set(PreferenceKey, (int)choice);
        Apply(choice);
        return true;
    }

    private static void Apply(AppThemeChoice choice)
    {
        if (Application.Current is not { } app)
        {
            return;
        }

        app.UserAppTheme = choice == AppThemeChoice.Dark ? AppTheme.Dark : AppTheme.Light;

        // Couleurs d'abord : les styles, créés ensuite, lisent les couleurs du thème choisi.
        var merged = app.Resources.MergedDictionaries;
        merged.Clear();
        merged.Add(choice == AppThemeChoice.Dark ? new DarkColors() : new LightColors());
        merged.Add(new AppStyles());
    }
}
