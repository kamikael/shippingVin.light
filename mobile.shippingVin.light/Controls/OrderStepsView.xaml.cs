using System.Collections;

namespace mobile.shippingVin.light.Controls;

/// <summary>Frise de la commande (voir <see cref="ViewModels.Orders.OrderSteps"/>).</summary>
public partial class OrderStepsView : ContentView
{
    public static readonly BindableProperty StepsProperty =
        BindableProperty.Create(nameof(Steps), typeof(IEnumerable), typeof(OrderStepsView));

    public OrderStepsView() => InitializeComponent();

    public IEnumerable? Steps
    {
        get => (IEnumerable?)GetValue(StepsProperty);
        set => SetValue(StepsProperty, value);
    }
}
