using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Auth;
using mobile.shippingVin.light.ViewModels.Delivery;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Orders;

/// <summary>Opérateur proposé à l'écran 09 (« Payer avec »).</summary>
public sealed partial class OperatorChoice(PaymentMethod method) : ObservableObject
{
    public PaymentMethod Method { get; } = method;
    public string Short { get; } = method == PaymentMethod.OrangeMoney ? "OM" : "MTN";
    public string Label { get; } = OrderTexts.PaymentLabel(method);
    public string Sub { get; } = "Validation sur votre téléphone";
    public Color BadgeColor { get; } = method == PaymentMethod.OrangeMoney ? Color.FromArgb("#FF7900") : Color.FromArgb("#FFCC00");

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>
/// Écran 09 « Livraison et paiement » (commande acceptée par le magasin et le livreur) : « Où vous livrer ? »,
/// « Payer avec » MTN MoMo / Orange Money, récapitulatif, « Payer 33 500 FCFA » qui lance le paiement (écran 10).
/// </summary>
public sealed partial class CheckoutViewModel(
    IOrdersApi orders,
    IPaymentsApi payments,
    IReferenceDataApi referenceData,
    AuthSession session,
    DeliveryLocationViewModel delivery,
    IApiErrorPresenter errors) : ViewModelBase(errors), IQueryAttributable
{
    private OrderResponse? _order;
    private string _reference = "";

    public DeliveryLocationViewModel Delivery { get; } = delivery;

    public ObservableCollection<OperatorChoice> Operators { get; } = [];

    [ObservableProperty] public partial bool IsLoaded { get; set; }
    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial string ArticlesLabel { get; set; } = "";
    [ObservableProperty] public partial string SubtotalText { get; set; } = "";
    [ObservableProperty] public partial string DeliveryText { get; set; } = "";
    [ObservableProperty] public partial string TotalText { get; set; } = "";
    [ObservableProperty] public partial string PayText { get; set; } = "Payer";

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue(OrderLiveViewModel.ReferenceParameter, out var value) && value?.ToString() is { Length: > 0 } reference)
        {
            _reference = Uri.UnescapeDataString(reference);
        }
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        var order = await RunAsync(() => orders.GetAsync(_reference));
        if (order is null)
        {
            return;
        }

        if (!order.CanPay)
        {
            // Plus en attente de paiement (payée, annulée, expirée…) : retour à l'écran précédent qui l'affiche.
            await Shell.Current.GoToAsync("..");
            return;
        }

        _order = order;
        Subtitle = $"{order.Reference} · acceptée par le magasin et le livreur";
        ArticlesLabel = OrderTexts.Articles(OrderTexts.ItemCount(order));
        SubtotalText = $"{Formats.Thousands(order.Subtotal)} FCFA";
        DeliveryText = $"{Formats.Thousands(order.DeliveryFee)} FCFA";
        TotalText = $"{Formats.Thousands(order.Total)} FCFA";
        PayText = $"Payer {Formats.Thousands(order.Total)} FCFA";
        Delivery.Prefill(order.Delivery.Latitude, order.Delivery.Longitude, order.Delivery.Landmark);

        if (Operators.Count == 0)
        {
            var methods = await RunAsync(() => referenceData.GetPaymentMethodsAsync()) ?? [];
            foreach (var method in methods.Select(m => m.Method).Where(OrderTexts.IsMobileMoney))
            {
                Operators.Add(new OperatorChoice(method));
            }
        }

        var selected = Operators.FirstOrDefault(o => o.Method == order.PaymentMethod) ?? Operators.FirstOrDefault();
        if (selected is not null)
        {
            SelectOperator(selected);
        }

        IsLoaded = true;
    }

    [RelayCommand]
    private void SelectOperator(OperatorChoice choice)
    {
        foreach (var o in Operators)
        {
            o.IsSelected = ReferenceEquals(o, choice);
        }
    }

    [RelayCommand]
    private async Task PayAsync()
    {
        if (_order is null || Operators.FirstOrDefault(o => o.IsSelected) is not { } choice || !Delivery.Validate())
        {
            return;
        }

        var phone = (await session.GetUserAsync())?.PhoneNumber;
        if (string.IsNullOrWhiteSpace(phone))
        {
            await Shell.Current.DisplayAlertAsync("Numéro manquant", "Ajoutez votre numéro Mobile Money dans Profil.", "OK");
            return;
        }

        // 1. Où livrer (zone de la ville du magasin vérifiée par l'API).
        var located = await SubmitAsync(() => orders.SetLocationAsync(_reference, Delivery.ToUpdateRequest()), ex =>
        {
            if (ApiErrors.Describe(ex) is { } message && ApiErrors.Code(ex) is "address_out_of_zone")
            {
                Delivery.ShowServerError(message);
                return true;
            }

            return false;
        });
        if (located is null)
        {
            return;
        }

        // 2. Opérateur choisi différent de celui de la commande.
        if (choice.Method != located.PaymentMethod
            && await RunAsync(() => orders.ChangePaymentMethodAsync(_reference, new ChangePaymentMethodRequest(choice.Method))) is null)
        {
            return;
        }

        // 3. Demande envoyée sur le téléphone.
        var payment = await RunAsync(() => payments.InitiateAsync(_reference, new InitiatePaymentRequest(phone)));
        if (payment is null)
        {
            return;
        }

        if (payment.Status != PaymentStatus.AwaitingConfirmation)
        {
            await Shell.Current.DisplayAlertAsync("Paiement non lancé", payment.Message, "OK");
            return;
        }

        var expires = payment.ExpiresAt is { } at ? DateTime.SpecifyKind(at, DateTimeKind.Utc).ToString("O") : "";
        await Shell.Current.GoToAsync(Routes.Payment, new Dictionary<string, object>
        {
            [OrderLiveViewModel.ReferenceParameter] = _reference,
            [PaymentViewModel.MethodParameter] = choice.Method.ToString(),
            [PaymentViewModel.AmountParameter] = _order.Total.ToString(System.Globalization.CultureInfo.InvariantCulture),
            [PaymentViewModel.PhoneParameter] = phone,
            [PaymentViewModel.ExpiresParameter] = expires,
        });
    }
}
