using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit de la page A3 « Livreurs » (back office, rôle Admin).</summary>
[Headers("Authorization: Bearer")]
public interface IAdminDriversApi
{
    /// <summary>Tableau A3 : puces Tous, À valider, Disponibles, En livraison, Suspendus ; ville ; nom ou téléphone.</summary>
    [Get("/" + ApiRoutes.Admin.Drivers)]
    Task<AdminDriversResponse> GetDriversAsync(
        [Query] AdminDriverFilter filter = AdminDriverFilter.All,
        [Query] Guid? cityId = null,
        [Query] string? search = null,
        [Query] int page = 1,
        [Query] int pageSize = 20,
        CancellationToken cancellationToken = default);

    [Get("/" + ApiRoutes.Admin.DriverById)]
    Task<AdminDriverDetailResponse> GetDriverAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Valide : photo et documents exigés pour son véhicule (sinon 409 « documents_missing »).</summary>
    [Post("/" + ApiRoutes.Admin.ApproveDriver)]
    Task<AdminDriverDetailResponse> ApproveAsync(Guid id, CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Admin.RejectDriver)]
    Task<AdminDriverDetailResponse> RejectAsync(Guid id, [Body] RejectDriverRequest request, CancellationToken cancellationToken = default);

    /// <summary>Suspend : il n'est plus disponible et ne reçoit plus de missions.</summary>
    [Post("/" + ApiRoutes.Admin.SuspendDriver)]
    Task<AdminDriverDetailResponse> SuspendAsync(Guid id, CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Admin.ReactivateDriver)]
    Task<AdminDriverDetailResponse> ReactivateAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// « Noter une remise d'espèces » : diminue ses espèces à reverser (date et admin enregistrés).
    /// Erreurs possibles (code) : cash_amount_too_high (409, plus que ce qu'il doit), cash_changed (409, modifié entre-temps).
    /// </summary>
    [Post("/" + ApiRoutes.Admin.DriverCashRemittances)]
    Task<AdminDriverDetailResponse> RecordCashRemittanceAsync(Guid id, [Body] RecordCashRemittanceRequest request, CancellationToken cancellationToken = default);
}
