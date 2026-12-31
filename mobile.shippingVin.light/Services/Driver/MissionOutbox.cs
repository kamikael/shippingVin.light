using System.Net;
using System.Text.Json;
using CommunityToolkit.Maui.Alerts;
using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services.Auth;
using Refit;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.Services.Driver;

/// <summary>Remise confirmée ou échec signalé, en attente d'envoi (enregistré sur le téléphone).</summary>
/// <param name="UserId">Livreur connecté au moment de l'action : seule sa session la renvoie.</param>
public sealed record PendingMissionOutcome(
    Guid UserId,
    string Reference,
    DeliverMissionRequest? Deliver,
    FailMissionRequest? Fail,
    DateTime SavedAt);

public enum MissionOutcomeResult
{
    /// <summary>Enregistré par le serveur.</summary>
    Sent = 1,

    /// <summary>Pas de réseau (ou serveur injoignable) : gardé, renvoyé automatiquement au retour du réseau.</summary>
    Queued = 2,
}

/// <summary>
/// Remise et échec de livraison du livreur (écran « Remise au client ») : si le réseau coupe au moment de confirmer,
/// l'action est gardée sur le téléphone (survit à la fermeture de l'app) et renvoyée dès que le réseau revient (retour
/// du réseau, retour dans l'app, écrans du livreur). Si la première tentative a en fait abouti (réponse perdue), le
/// renvoi est refusé par le serveur : on relit la mission et, si elle est déjà livrée ou en échec, c'est réussi.
/// Les actions ne sont pas effacées à la déconnexion : elles partent quand ce livreur se reconnecte.
/// </summary>
public sealed class MissionOutbox(
    IDriverSpaceApi driverSpace,
    IConnectivityService connectivity,
    AuthSession session,
    IPreferences preferences,
    ILogger<MissionOutbox> logger)
{
    private const string PreferenceKey = "driver.outbox.v1";

    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _flushing = new(1, 1);
    private bool _started;

    /// <summary>Une action en attente est partie (ou a été abandonnée) : les écrans se rechargent.</summary>
    public event EventHandler? Changed;

    /// <summary>Renvoi automatique au retour du réseau et au retour dans l'app (idempotent).</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_started)
            {
                return;
            }

            _started = true;
        }

        connectivity.ConnectivityChanged += (_, connected) =>
        {
            if (connected)
            {
                _ = FlushAsync();
            }
        };
        AppLifecycle.Resumed += (_, _) => _ = FlushAsync();
    }

    /// <summary>Références en attente d'envoi pour le livreur connecté.</summary>
    public async Task<IReadOnlyList<string>> PendingReferencesAsync()
    {
        var user = await session.GetUserAsync();
        return user is null ? [] : Read().Where(o => o.UserId == user.Id).Select(o => o.Reference).ToList();
    }

    /// <summary>
    /// Envoie la remise ou l'échec ; sans réseau, l'action est gardée et renvoyée plus tard (<see cref="MissionOutcomeResult.Queued"/>).
    /// Un refus du serveur (pièce non vérifiée, mission plus à lui…) remonte en exception, comme un appel normal.
    /// </summary>
    public async Task<MissionOutcomeResult> SendAsync(string reference, DeliverMissionRequest? deliver, FailMissionRequest? fail)
    {
        var user = await session.GetUserAsync() ?? throw new InvalidOperationException("Aucun livreur connecté.");
        var outcome = new PendingMissionOutcome(user.Id, reference, deliver, fail, DateTime.UtcNow);
        try
        {
            await SendCoreAsync(outcome);
            return MissionOutcomeResult.Sent;
        }
        catch (Exception ex) when (ApiErrors.IsNetworkError(ex))
        {
            logger.LogInformation(ex, "Mission {Reference} : pas de réseau, action gardée pour plus tard.", reference);
            Write(list => list.Add(outcome));
            return MissionOutcomeResult.Queued;
        }
    }

    /// <summary>Renvoie les actions en attente du livreur connecté (rien si hors réseau ou déjà en cours).</summary>
    public async Task FlushAsync()
    {
        if (!connectivity.IsConnected || !await _flushing.WaitAsync(0))
        {
            return;
        }

        var changed = false;
        try
        {
            var user = await session.GetUserAsync();
            if (user is null)
            {
                return;
            }

            foreach (var outcome in Read().Where(o => o.UserId == user.Id).ToList())
            {
                try
                {
                    await SendCoreAsync(outcome);
                    changed |= Forget(outcome);
                    await ToastAsync(SentText(outcome));
                }
                catch (Exception ex) when (ApiErrors.IsNetworkError(ex))
                {
                    return; // toujours pas de réseau : on réessaiera au prochain retour
                }
                catch (Exception ex) when (IsRefused(ex))
                {
                    changed |= Forget(outcome);
                    if (await AlreadyRecordedAsync(outcome))
                    {
                        await ToastAsync(SentText(outcome)); // la 1re tentative avait abouti (réponse perdue)
                        continue;
                    }

                    logger.LogWarning(ex, "Mission {Reference} : action en attente refusée par le serveur.", outcome.Reference);
                    await AlertAsync(outcome, ApiErrors.Describe(ex) ?? "La demande n'a pas pu aboutir.");
                }
                catch (Exception ex)
                {
                    // Erreur serveur passagère, session à renouveler… : on garde l'action pour le prochain essai.
                    logger.LogWarning(ex, "Mission {Reference} : renvoi reporté.", outcome.Reference);
                    return;
                }
            }
        }
        finally
        {
            _flushing.Release();
            if (changed)
            {
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private Task SendCoreAsync(PendingMissionOutcome outcome) => outcome switch
    {
        { Deliver: { } deliver } => driverSpace.DeliverAsync(outcome.Reference, deliver),
        { Fail: { } fail } => driverSpace.FailAsync(outcome.Reference, fail),
        _ => Task.CompletedTask,
    };

    /// <summary>Refus définitif du serveur (4xx métier) ; pas une session expirée ni une limite de débit.</summary>
    private static bool IsRefused(Exception ex) =>
        ApiErrors.Unwrap(ex) is ApiException { StatusCode: var status }
        && (int)status is >= 400 and < 500
        && status is not (HttpStatusCode.Unauthorized or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests);

    private async Task<bool> AlreadyRecordedAsync(PendingMissionOutcome outcome)
    {
        try
        {
            var detail = await driverSpace.GetMissionAsync(outcome.Reference);
            var expected = outcome.Deliver is not null ? DeliveryStatus.Delivered : DeliveryStatus.Failed;
            return detail.Mission.DeliveryStatus == expected;
        }
        catch (Exception ex) when (ApiErrors.Describe(ex) is not null)
        {
            return false;
        }
    }

    private static string SentText(PendingMissionOutcome outcome) => outcome.Deliver is not null
        ? $"Remise de {outcome.Reference} envoyée."
        : $"Échec de livraison de {outcome.Reference} envoyé.";

    private static Task ToastAsync(string text) =>
        MainThread.InvokeOnMainThreadAsync(() => Toast.Make(text).Show());

    private static Task AlertAsync(PendingMissionOutcome outcome, string reason) =>
        MainThread.InvokeOnMainThreadAsync(async () =>
        {
            if (Shell.Current is { } shell)
            {
                var what = outcome.Deliver is not null ? "La remise" : "L'échec de livraison";
                await shell.DisplayAlertAsync("Envoi refusé",
                    $"{what} de {outcome.Reference} n'a pas pu être enregistré : {reason}\nContactez BOIT EXPRESS.", "OK");
            }
        });

    private bool Forget(PendingMissionOutcome outcome) =>
        Write(list => list.RemoveAll(o => o.UserId == outcome.UserId && o.Reference == outcome.Reference && o.SavedAt == outcome.SavedAt) > 0);

    private List<PendingMissionOutcome> Read()
    {
        lock (_gate)
        {
            return Load();
        }
    }

    private T Write<T>(Func<List<PendingMissionOutcome>, T> change)
    {
        lock (_gate)
        {
            var list = Load();
            var result = change(list);
            if (list.Count == 0)
            {
                preferences.Remove(PreferenceKey);
            }
            else
            {
                preferences.Set(PreferenceKey, JsonSerializer.Serialize(list, MobileJsonContext.Default.ListPendingMissionOutcome));
            }

            return result;
        }
    }

    private void Write(Action<List<PendingMissionOutcome>> change) => Write(list =>
    {
        change(list);
        return 0;
    });

    private List<PendingMissionOutcome> Load()
    {
        var json = preferences.Get<string?>(PreferenceKey, null);
        if (string.IsNullOrEmpty(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize(json, MobileJsonContext.Default.ListPendingMissionOutcome) ?? [];
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Actions de livraison en attente illisibles : remises à zéro.");
            preferences.Remove(PreferenceKey);
            return [];
        }
    }
}
