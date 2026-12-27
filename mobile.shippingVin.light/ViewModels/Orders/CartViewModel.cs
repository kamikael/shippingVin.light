using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Auth;
using mobile.shippingVin.light.Services.Cart;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Cart;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Orders;

/// <summary>Ligne du panier (écran 08).</summary>
public sealed partial class CartLineItem(CartLine line) : ObservableObject
{
    public Guid ProductId { get; } = line.ProductId;
    public string Name { get; } = line.Name;
    public ImageSource? Photo { get; } = ApiImages.Source(line.PhotoUrl);
    public string? Volume { get; } = line.VolumeCl is { } cl ? $"{cl} cl" : null;
    public string Price { get; } = Formats.Fcfa(line.UnitPrice);
    public int Quantity { get; } = line.Quantity;
    public bool CanIncrease { get; } = line.Quantity < line.Stock;
}

/// <summary>Mode de paiement proposé (écran 08) : Mobile Money ou paiement à la livraison.</summary>
public sealed partial class PaymentChoice(string label, string sub, bool mobileMoney) : ObservableObject
{
    public string Label { get; } = label;
    public string Sub { get; } = sub;
    public bool IsMobileMoney { get; } = mobileMoney;

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>
/// Écran 08 « Mon panier » : lignes et quantités, sous-total, livraison de la ville du magasin, total, mode de paiement.
/// « Valider la commande » crée la commande (sans adresse : elle est donnée après l'accord du magasin et du livreur).
/// Mobile Money → attente de l'accord (08b) ; paiement à la livraison → suivi (11b).
/// </summary>
public sealed partial class CartViewModel(
    CartService cart,
    IOrdersApi orders,
    IStoresApi stores,
    IReferenceDataApi referenceData,
    AuthSession session,
    IApiErrorPresenter errors) : ViewModelBase(errors)
{
    private Guid? _feeForStore;
    private PaymentMethod _mobileMoneyMethod = PaymentMethod.MtnMobileMoney;

    public ObservableCollection<CartLineItem> Lines { get; } = [];

    public ObservableCollection<PaymentChoice> PaymentChoices { get; } = [];

    [ObservableProperty] public partial bool IsEmpty { get; set; } = true;
    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial string SubtotalText { get; set; } = "";
    [ObservableProperty] public partial string DeliveryLabel { get; set; } = "Livraison";
    [ObservableProperty] public partial string DeliveryText { get; set; } = "—";
    [ObservableProperty] public partial string TotalText { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PlaceOrderCommand))]
    public partial decimal? DeliveryFee { get; set; }

    [RelayCommand]
    private async Task LoadAsync()
    {
        Refresh();
        if (IsEmpty)
        {
            return;
        }

        if (PaymentChoices.Count == 0)
        {
            await LoadPaymentChoicesAsync();
        }

        if (cart.StoreId is { } storeId && _feeForStore != storeId)
        {
            await LoadDeliveryFeeAsync(storeId);
        }
    }

    [RelayCommand]
    private void Increase(CartLineItem line)
    {
        cart.SetQuantity(line.ProductId, line.Quantity + 1);
        Refresh();
    }

    [RelayCommand]
    private void Decrease(CartLineItem line)
    {
        if (line.Quantity <= 1)
        {
            cart.Remove(line.ProductId);
        }
        else
        {
            cart.SetQuantity(line.ProductId, line.Quantity - 1);
        }

        Refresh();
    }

    [RelayCommand]
    private void SelectPayment(PaymentChoice choice)
    {
        foreach (var c in PaymentChoices)
        {
            c.IsSelected = ReferenceEquals(c, choice);
        }
    }

    [RelayCommand]
    private Task BrowseStoresAsync() => Shell.Current.GoToAsync("//client-home");

    private bool CanPlaceOrder() => !IsEmpty && DeliveryFee is not null;

    [RelayCommand(CanExecute = nameof(CanPlaceOrder))]
    private async Task PlaceOrderAsync()
    {
        if (cart.StoreId is not { } storeId || PaymentChoices.FirstOrDefault(c => c.IsSelected) is not { } choice)
        {
            return;
        }

        var phone = (await session.GetUserAsync())?.PhoneNumber;
        if (string.IsNullOrWhiteSpace(phone))
        {
            await Shell.Current.DisplayAlertAsync("Numéro manquant", "Ajoutez votre numéro de téléphone dans Profil : le livreur doit pouvoir vous appeler.", "OK");
            return;
        }

        var method = choice.IsMobileMoney ? _mobileMoneyMethod : PaymentMethod.CashOnDelivery;
        var request = new CreateOrderRequest(
            storeId,
            cart.Lines.Select(l => new OrderLineRequest(l.ProductId, l.Quantity)).ToList(),
            method,
            new DeliveryAddressRequest(null, null, null, phone)); // adresse donnée après l'accord (09 ou 11b)

        var order = await RunAsync(() => orders.CreateAsync(request));
        if (order is null)
        {
            return;
        }

        cart.Clear();
        Refresh();
        var route = choice.IsMobileMoney ? Routes.OrderWaiting : Routes.OrderTracking;
        await Shell.Current.GoToAsync($"{route}?{OrderLiveViewModel.ReferenceParameter}={Uri.EscapeDataString(order.Reference)}");
    }

    private void Refresh()
    {
        var lines = cart.Lines;
        Lines.Clear();
        foreach (var line in lines)
        {
            Lines.Add(new CartLineItem(line));
        }

        IsEmpty = lines.Count == 0;
        Subtitle = $"{OrderTexts.Articles(cart.ItemCount)} · {cart.StoreName}";
        SubtotalText = $"{Formats.Thousands(cart.Total)} FCFA";
        UpdateTotal();
        PlaceOrderCommand.NotifyCanExecuteChanged();
    }

    private void UpdateTotal()
    {
        DeliveryText = DeliveryFee is { } fee ? $"{Formats.Thousands(fee)} FCFA" : "—";
        TotalText = $"{Formats.Thousands(cart.Total + (DeliveryFee ?? 0))} FCFA";
    }

    partial void OnDeliveryFeeChanged(decimal? value) => UpdateTotal();

    private async Task LoadDeliveryFeeAsync(Guid storeId)
    {
        // Livraison dans la ville du magasin (même si le client a une autre ville par défaut).
        var store = await RunAsync(() => stores.GetStoreAsync(storeId));
        var cities = store is null ? null : await RunAsync(() => referenceData.GetCitiesAsync());
        var city = cities?.FirstOrDefault(c => c.Id == store!.CityId);
        if (city is null)
        {
            return;
        }

        _feeForStore = storeId;
        DeliveryLabel = $"Livraison · {city.Name}";
        DeliveryFee = city.DeliveryFee;
    }

    private async Task LoadPaymentChoicesAsync()
    {
        var methods = await RunAsync(() => referenceData.GetPaymentMethodsAsync());
        if (methods is null)
        {
            return;
        }

        var enabled = methods.Select(m => m.Method).ToHashSet();
        if (enabled.Contains(PaymentMethod.MtnMobileMoney) || enabled.Contains(PaymentMethod.OrangeMoney))
        {
            // L'opérateur exact se choisit à l'écran 09, au moment de payer.
            _mobileMoneyMethod = enabled.Contains(PaymentMethod.MtnMobileMoney) ? PaymentMethod.MtnMobileMoney : PaymentMethod.OrangeMoney;
            PaymentChoices.Add(new PaymentChoice("Mobile Money", "MTN MoMo ou Orange Money, après l'accord du magasin et du livreur", true));
        }

        if (enabled.Contains(PaymentMethod.CashOnDelivery))
        {
            PaymentChoices.Add(new PaymentChoice("Paiement à la livraison", "En espèces, au livreur", false));
        }

        if (PaymentChoices.Count > 0)
        {
            PaymentChoices[0].IsSelected = true;
        }
    }
}
