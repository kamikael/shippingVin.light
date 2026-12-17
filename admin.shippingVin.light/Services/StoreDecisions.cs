using admin.shippingVin.light.Components.Shared;
using MudBlazor;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Stores;

namespace admin.shippingVin.light.Services;

/// <summary>
/// Décisions de l'admin sur un magasin (écran A2) : confirmation, appel API, message, puis mise à jour
/// de la pastille « à valider » de la barre latérale. Renvoie le magasin à jour, ou null (annulé ou erreur affichée).
/// </summary>
public sealed class StoreDecisions(
    IAdminStoresApi stores,
    IDialogService dialogs,
    ApiErrorHandler errors,
    PendingCountsState pendingCounts)
{
    public const int MaxReasonLength = 300;

    public Task<AdminStoreDetailResponse?> ApproveAsync(Guid id, string name, string cityName) =>
        DecideAsync(
            "Valider le magasin ?",
            $"« {name} » sera visible tout de suite par les clients de {cityName}.",
            "Valider",
            danger: false,
            () => stores.ApproveAsync(id),
            "Magasin validé : il est visible dans l'app.");

    /// <param name="reason">Motif montré au magasin ; obligatoire.</param>
    public Task<AdminStoreDetailResponse?> RejectAsync(Guid id, string name, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("Le motif du refus est obligatoire.", nameof(reason));
        }

        return DecideAsync(
            "Refuser la demande ?",
            $"« {name} » sera refusé avec le motif : « {reason.Trim()} ». Le magasin pourra corriger et renvoyer sa demande.",
            "Refuser",
            danger: true,
            () => stores.RejectAsync(id, new RejectStoreRequest(reason.Trim())),
            "Demande refusée.");
    }

    public Task<AdminStoreDetailResponse?> SuspendAsync(Guid id, string name) =>
        DecideAsync(
            "Suspendre le magasin ?",
            $"« {name} » disparaîtra immédiatement de l'app et ne recevra plus de commandes.",
            "Suspendre",
            danger: true,
            () => stores.SuspendAsync(id),
            "Magasin suspendu.");

    public Task<AdminStoreDetailResponse?> ReactivateAsync(Guid id, string name) =>
        DecideAsync(
            "Réactiver le magasin ?",
            $"« {name} » réapparaîtra dans l'app et pourra de nouveau recevoir des commandes.",
            "Réactiver",
            danger: false,
            () => stores.ReactivateAsync(id),
            "Magasin réactivé.");

    /// <summary>Motif envoyé : le motif choisi, complété des précisions ; « Autre » = les précisions seules.</summary>
    public static string? ComposeReason(string? choice, string? details)
    {
        var detail = string.IsNullOrWhiteSpace(details) ? null : details.Trim();
        return choice switch
        {
            null or "" => null,
            OtherReason => detail,
            _ when detail is null => choice,
            _ => $"{choice} : {detail}",
        };
    }

    public const string OtherReason = "Autre";

    private async Task<AdminStoreDetailResponse?> DecideAsync(
        string title, string message, string confirmText, bool danger,
        Func<Task<AdminStoreDetailResponse>> call, string success)
    {
        if (!await dialogs.ConfirmAsync(title, message, confirmText, danger))
        {
            return null;
        }

        var result = await errors.RunAsync(call, success);

        // Pastille « à valider » : à jour après chaque action (même en cas d'erreur, ex. déjà traité par un autre admin).
        await pendingCounts.RefreshAsync();
        return result;
    }
}
