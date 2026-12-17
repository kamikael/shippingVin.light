namespace mobile.shippingVin.light.Pages;

public partial class PlaceholderPage : ContentPage
{
    public static readonly BindableProperty MessageProperty =
        BindableProperty.Create(nameof(Message), typeof(string), typeof(PlaceholderPage), "Bientôt disponible.");

    public PlaceholderPage()
    {
        InitializeComponent();
    }

    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }
}
