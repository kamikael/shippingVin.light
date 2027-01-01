namespace mobile.shippingVin.light.Controls;

/// <summary>
/// Flèche « Retour » dans la page (maquettes 02 à 04), pour les écrans sans barre de navigation Shell.
/// Revient à la page précédente de la pile ; le bouton retour d'Android fait la même chose.
/// Avec une <see cref="Button.Command"/>, c'est elle qui décide (ex. confirmation avant de quitter).
/// </summary>
public sealed class BackButton : ImageButton
{
    public BackButton()
    {
        WidthRequest = 44;
        HeightRequest = 44;
        Padding = new Thickness(10);
        Margin = new Thickness(-10, 0, 0, 0); // aligne la flèche sur la marge du contenu
        BackgroundColor = Colors.Transparent; // choisit aussi la flèche (OnPropertyChanged)
        HorizontalOptions = LayoutOptions.Start;
        SemanticProperties.SetDescription(this, "Retour");
        Clicked += async (_, _) =>
        {
            if (Command is null && Shell.Current?.Navigation.NavigationStack.Count > 1)
            {
                await Shell.Current.GoToAsync("..");
            }
        };
    }

    protected override void OnPropertyChanged(string? propertyName = null)
    {
        base.OnPropertyChanged(propertyName);
        if (propertyName == nameof(BackgroundColor))
        {
            UpdateArrow();
        }
    }

    /// <summary>
    /// Flèche noire sur fond clair, claire sur fond foncé : le fond du bouton s'il en a un (rond crème, blanc sur photo),
    /// sinon celui de la page, qui suit le thème choisi (Profil › Apparence).
    /// </summary>
    private void UpdateArrow()
    {
        var background = BackgroundColor;
        var darkBehind = background is null || background.Alpha < 0.5f
            ? Application.Current?.RequestedTheme == AppTheme.Dark
            : background.GetLuminosity() < 0.5f;
        Source = darkBehind ? "ic_back_light.png" : "ic_back.png";
    }
}
