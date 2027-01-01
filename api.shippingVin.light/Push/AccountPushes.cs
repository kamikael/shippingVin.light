using api.shippingVin.light.Stores;
using shared.shippingVin.light.Contracts.Devices;

namespace api.shippingVin.light.Push;

/// <summary>Compte magasin ou livreur validé ou refusé par l'admin : notification sans le motif (lu dans l'app).</summary>
public static class AccountPushes
{
    private static readonly Dictionary<string, string> Data = new() { [PushData.Type] = PushData.Account };

    public static PushMessage? ForStore(StoreDecision decision) => decision switch
    {
        StoreDecision.Approved => new("Magasin validé", "Votre magasin est validé : vous pouvez recevoir des commandes.", Data),
        StoreDecision.Rejected => new("Demande non retenue", "Votre demande de magasin n'a pas été validée. Ouvrez l'app pour en voir le motif.", Data),
        _ => null,
    };

    public static PushMessage DriverApproved { get; } =
        new("Compte livreur validé", "Votre compte est validé : passez « Disponible » pour recevoir des missions.", Data);

    public static PushMessage DriverRejected { get; } =
        new("Demande non retenue", "Votre demande de livreur n'a pas été validée. Ouvrez l'app pour en voir le motif.", Data);
}
