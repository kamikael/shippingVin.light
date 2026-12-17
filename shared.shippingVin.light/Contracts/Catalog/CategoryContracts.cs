using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Catalog;

/// <summary>Catégorie active, dans l'ordre d'affichage (filtres de l'écran 06).</summary>
public sealed record CategoryResponse(Guid Id, string Name, CategoryGroup Group, int DisplayOrder);

public sealed record AdminCategoryResponse(Guid Id, string Name, CategoryGroup Group, int DisplayOrder, bool IsActive);

/// <param name="CategoryIds">Toutes les catégories, dans le nouvel ordre d'affichage.</param>
public sealed record ReorderCategoriesRequest(IReadOnlyList<Guid> CategoryIds);

/// <summary>Création ou modification d'une catégorie.</summary>
public sealed record SaveCategoryRequest(string Name, CategoryGroup Group, int DisplayOrder, bool IsActive);
