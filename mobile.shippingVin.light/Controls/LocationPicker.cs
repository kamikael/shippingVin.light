#if MAPS
using Microsoft.Maui.Controls.Maps;
using Microsoft.Maui.Maps;
#endif
using DeviceLocation = Microsoft.Maui.Devices.Sensors.Location;

namespace mobile.shippingVin.light.Controls;

/// <summary>
/// Mini-carte avec épingle : l'épingle reste au centre et le client fait glisser la carte (ou touche un point)
/// pour la poser sur sa porte. <see cref="Position"/> (liaison bidirectionnelle) = position finale de l'épingle,
/// celle envoyée au livreur.
/// Sans carte (Windows, Android sans clé Google Maps) : le contrôle est masqué ; la position GPS reste utilisable.
/// </summary>
public sealed class LocationPicker : ContentView
{
    public static readonly BindableProperty PositionProperty = BindableProperty.Create(
        nameof(Position), typeof(DeviceLocation), typeof(LocationPicker), null, BindingMode.TwoWay,
        propertyChanged: (b, _, value) => ((LocationPicker)b).OnPositionChanged(value as DeviceLocation));

    /// <summary>La carte est-elle disponible sur cet appareil (sinon : affichage texte seulement) ?</summary>
#if MAPS
    public static bool IsSupported => true;
#else
    public static bool IsSupported => false;
#endif

    /// <summary>Déplacement en dessous duquel on ne touche à rien (arrondis de la carte).</summary>
    private const double ToleranceKm = 0.005;

    public DeviceLocation? Position
    {
        get => (DeviceLocation?)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

#if MAPS
    private readonly Microsoft.Maui.Controls.Maps.Map _map;

    public LocationPicker()
    {
        _map = new Microsoft.Maui.Controls.Maps.Map
        {
            MapType = MapType.Street,
            IsShowingUser = false,
            IsTrafficEnabled = false,
            IsScrollEnabled = true,
            IsZoomEnabled = true,
        };
        _map.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Microsoft.Maui.Controls.Maps.Map.VisibleRegion) && _map.VisibleRegion is { } region)
            {
                PinMovedTo(region.Center);
            }
        };
        _map.MapClicked += (_, e) => MoveMap(e.Location, keepZoom: true);

        // Pointe de l'épingle sur le centre exact de la carte.
        var pin = new Label
        {
            Text = "📍",
            FontSize = 34,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            TranslationY = -17,
            InputTransparent = true,
        };
        SemanticProperties.SetDescription(_map, "Carte : faites glisser pour placer l'épingle sur votre porte");

        Content = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 },
            HeightRequest = 200,
            Content = new Grid { Children = { _map, pin } },
        };
        IsVisible = false; // visible dès qu'une position est connue
    }

    private void OnPositionChanged(DeviceLocation? position)
    {
        IsVisible = position is not null;
        if (position is not null)
        {
            MoveMap(position, keepZoom: _map.VisibleRegion is not null);
        }
    }

    private void MoveMap(DeviceLocation target, bool keepZoom)
    {
        var current = _map.VisibleRegion;
        if (current is not null && DeviceLocation.CalculateDistance(current.Center, target, DistanceUnits.Kilometers) < ToleranceKm)
        {
            return;
        }

        var radius = keepZoom && current is not null ? current.Radius : Distance.FromMeters(250);
        _map.MoveToRegion(MapSpan.FromCenterAndRadius(target, radius));
    }

    private void PinMovedTo(DeviceLocation center)
    {
        if (Position is { } position && DeviceLocation.CalculateDistance(position, center, DistanceUnits.Kilometers) < ToleranceKm)
        {
            return;
        }

        Position = new DeviceLocation(center.Latitude, center.Longitude);
    }
#else
    public LocationPicker() => IsVisible = false;

    private void OnPositionChanged(DeviceLocation? position)
    {
        // Pas de carte : rien à déplacer.
    }
#endif
}
