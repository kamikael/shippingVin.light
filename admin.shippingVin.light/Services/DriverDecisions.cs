using admin.shippingVin.light.Api;
using admin.shippingVin.light.Components.Shared;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;
using MudBlazor;

namespace admin.shippingVin.light.Services;

/// <summary>Décisions sur un livreur (page A3) : confirmation, appel, message, pastille « à valider » à jour.</summary>
public sealed class DriverDecisions(IAdminDriversApi drivers, IDialogService dialogs, ApiErrorHandler errors, PendingCountsState pendingCounts)
{
    /// <summary>Motifs de refus proposés ; le texte choisi est montré au livreur.</summary>
    public static readonly string[] RejectionReasons =
    [
        "Document illisible",
        "Pièce d'identité expirée",
        "Permis de conduire manquant ou non valide",
        "Photo non conforme (visage pas visible)",
    ];

    public Task<AdminDriverDetailResponse?> ApproveAsync(Guid id, string name, string cityName) =>
        DecideAsync("Valider le livreur ?",
            $"{name} pourra passer « disponible » et recevoir tout de suite les missions de {cityName}.",
            "Valider", danger: false, () => drivers.ApproveAsync(id), "Livreur validé.");

    public Task<AdminDriverDetailResponse?> RejectAsync(Guid id, string name, string reason) =>
        DecideAsync("Refuser la demande ?",
            $"La demande de {name} sera refusée avec le motif : « {reason.Trim()} ». Il pourra renvoyer ses documents.",
            "Refuser", danger: true, () => drivers.RejectAsync(id, new RejectDriverRequest(reason.Trim())), "Demande refusée.");

    public Task<AdminDriverDetailResponse?> SuspendAsync(Guid id, string name) =>
        DecideAsync("Suspendre le livreur ?",
            $"{name} ne sera plus disponible et ne recevra plus de missions. Une mission déjà acceptée reste à terminer.",
            "Suspendre", danger: true, () => drivers.SuspendAsync(id), "Livreur suspendu.");

    public Task<AdminDriverDetailResponse?> ReactivateAsync(Guid id, string name) =>
        DecideAsync("Réactiver le livreur ?",
            $"{name} pourra de nouveau passer « disponible » et recevoir des missions.",
            "Réactiver", danger: false, () => drivers.ReactivateAsync(id), "Livreur réactivé.");

    private async Task<AdminDriverDetailResponse?> DecideAsync(
        string title, string message, string confirmText, bool danger, Func<Task<AdminDriverDetailResponse>> call, string success)
    {
        if (!await dialogs.ConfirmAsync(title, message, confirmText, danger))
        {
            return null;
        }

        var result = await errors.RunAsync(call, success);
        await pendingCounts.RefreshAsync(); // pastille « Livreurs (1) »
        return result;
    }
}

/// <summary>Libellés de la page A3.</summary>
public static class DriverLabels
{
    /// <summary>Statut affiché : À valider, En livraison, Disponible, Hors ligne, Suspendu, Refusé.</summary>
    public static (string Label, BadgeTone Tone) Status(AdminDriverListItem d) => d.Status switch
    {
        DriverStatus.Pending => ("À valider", BadgeTone.Warning),
        DriverStatus.Rejected => ("Refusé", BadgeTone.Danger),
        DriverStatus.Suspended => ("Suspendu", BadgeTone.Danger),
        _ when d.IsOnMission => ("En livraison", BadgeTone.Progress),
        _ when d.IsAvailable => ("Disponible", BadgeTone.Success),
        _ => ("Hors ligne", BadgeTone.Neutral),
    };

    public static string Vehicle(VehicleType vehicle) => vehicle switch
    {
        VehicleType.Motorbike => "Moto",
        VehicleType.Bicycle => "Vélo",
        _ => "Voiture",
    };

    /// <summary>« Carte grise de la moto ».</summary>
    public static string Document(DriverDocumentType type, VehicleType vehicle) => type == DriverDocumentType.VehicleRegistration
        ? $"Carte grise de la {(vehicle == VehicleType.Car ? "voiture" : "moto")}"
        : DriverDocuments.Label(type);

    /// <summary>« Ernest T. ».</summary>
    public static string ShortName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 ? fullName : $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.";
    }

    /// <summary>« +237 6 55 21 08 74 ».</summary>
    public static string Phone(string? phone)
    {
        if (phone is not { Length: 13 } || !phone.StartsWith("+237", StringComparison.Ordinal))
        {
            return phone ?? "—";
        }

        var n = phone[4..];
        return $"+237 {n[0]} {n[1..3]} {n[3..5]} {n[5..7]} {n[7..]}";
    }
}
