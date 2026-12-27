using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Orders;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Orders;

/// <summary>
/// Écran 10 « Paiement Mobile Money » : « Validez le paiement sur votre téléphone », montant et numéro masqué,
/// 3 étapes, compte à rebours. Pas de bouton « J'ai validé » : seul le serveur confirme. Confirmé → le suivi (11)
/// s'ouvre tout seul. Refus ou délai dépassé → message et retour à 09.
/// </summary>
public sealed partial class PaymentViewModel(IOrdersApi orders, OrderUpdates updates, TimeProvider time, IApiErrorPresenter errors)
    : OrderLiveViewModel(orders, updates, errors)
{
    public const string MethodParameter = "method";
    public const string AmountParameter = "amount";
    public const string PhoneParameter = "phone";
    public const string ExpiresParameter = "expires";

    private DateTimeOffset? _expiresAt;
    private IDispatcherTimer? _countdown;
    private bool _finished;

    [ObservableProperty] public partial string Request { get; set; } = "";
    [ObservableProperty] public partial string Amount { get; set; } = "";
    [ObservableProperty] public partial string SentTo { get; set; } = "";
    [ObservableProperty] public partial string StepOne { get; set; } = "";
    [ObservableProperty] public partial string Countdown { get; set; } = "";
    [ObservableProperty] public partial bool HasCountdown { get; set; }

    protected override TimeSpan PollInterval => TimeSpan.FromSeconds(5);

    public override void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        base.ApplyQueryAttributes(query);
        var method = Enum.TryParse<PaymentMethod>(Arg(query, MethodParameter), out var m) ? m : PaymentMethod.MtnMobileMoney;
        var amount = decimal.TryParse(Arg(query, AmountParameter), NumberStyles.Number, CultureInfo.InvariantCulture, out var a) ? a : 0;

        Request = OrderTexts.PaymentLabel(method);
        Amount = $"{Formats.Thousands(amount)} FCFA";
        SentTo = OrderTexts.MaskedPhone(Arg(query, PhoneParameter));
        StepOne = $"Ouvrez la notification {OrderTexts.OperatorShort(method)} reçue.";
        _expiresAt = DateTimeOffset.TryParse(Arg(query, ExpiresParameter), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal, out var expires) ? expires : null;
        HasCountdown = _expiresAt is not null;
    }

    private static string? Arg(IDictionary<string, object> query, string key) =>
        query.TryGetValue(key, out var value) ? value?.ToString() : null;

    public async Task AppearAsync()
    {
        StartCountdown();
        await StartAsync();
    }

    public void Disappear()
    {
        _countdown?.Stop();
        Stop();
    }

    protected override async Task OnOrderLoadedAsync(OrderResponse order)
    {
        if (order.PaymentStatus == PaymentStatus.Paid || OrderTexts.IsInProgress(order.Status))
        {
            await FinishAsync(paid: true, null);
        }
        else if (order.PaymentStatus is PaymentStatus.Failed or PaymentStatus.Expired || !order.CanPay)
        {
            await FinishAsync(paid: false, order.PaymentStatus == PaymentStatus.Expired
                ? "Le paiement n'a pas été validé à temps. " + PaymentMessages.RetryOrPayOnDelivery
                : "Le paiement n'a pas abouti. " + PaymentMessages.RetryOrPayOnDelivery);
        }
    }

    protected override Task OnPaymentChangedAsync(PaymentStatusChangedEvent payment) => payment.Status switch
    {
        PaymentStatus.AwaitingConfirmation => Task.CompletedTask,
        PaymentStatus.Paid or PaymentStatus.RefundPending => FinishAsync(paid: true, null),
        _ => FinishAsync(paid: false, payment.Message),
    };

    /// <summary>« Changer de moyen de paiement » : retour à 09.</summary>
    [RelayCommand]
    private async Task ChangeMethodAsync()
    {
        Disappear();
        await Shell.Current.GoToAsync("..");
    }

    private async Task FinishAsync(bool paid, string? message)
    {
        if (_finished)
        {
            return;
        }

        _finished = true;
        Disappear();
        if (paid)
        {
            await GoToTrackingAsync(Reference); // confirmé par le serveur : le suivi s'ouvre tout seul
            return;
        }

        await Shell.Current.DisplayAlertAsync("Paiement non abouti", message ?? PaymentMessages.RetryOrPayOnDelivery, "OK");
        await Shell.Current.GoToAsync(".."); // retour à 09 : nouvel essai, autre opérateur
    }

    private void StartCountdown()
    {
        if (_expiresAt is null || Application.Current is not { } app)
        {
            return;
        }

        _countdown ??= app.Dispatcher.CreateTimer();
        _countdown.Interval = TimeSpan.FromSeconds(1);
        _countdown.Tick -= OnTick;
        _countdown.Tick += OnTick;
        UpdateCountdown();
        _countdown.Start();
    }

    private void OnTick(object? sender, EventArgs e) => UpdateCountdown();

    private void UpdateCountdown()
    {
        var left = _expiresAt!.Value - time.GetUtcNow();
        Countdown = left <= TimeSpan.Zero ? "00:00" : $"{(int)left.TotalMinutes:00}:{left.Seconds:00}";
        if (left <= TimeSpan.Zero)
        {
            _countdown?.Stop(); // le serveur annonce l'expiration : on attend son résultat
        }
    }
}
