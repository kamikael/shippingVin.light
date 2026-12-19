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
        Source = "ic_back.png";
        WidthRequest = 44;
        HeightRequest = 44;
        Padding = new Thickness(10);
        Margin = new Thickness(-10, 0, 0, 0); // aligne la flèche sur la marge du contenu
        BackgroundColor = Colors.Transparent;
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
}
