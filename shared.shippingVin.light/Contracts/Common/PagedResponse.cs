namespace shared.shippingVin.light.Contracts.Common;

/// <summary>Une page de résultats.</summary>
/// <param name="Page">Numéro de page, à partir de 1.</param>
/// <param name="TotalCount">Nombre total d'éléments, toutes pages confondues.</param>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public bool HasNextPage => Page < TotalPages;
}
