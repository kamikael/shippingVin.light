using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Catalog;

/// <summary>Catégorie active, dans l'ordre d'affichage (filtres de l'écran 06).</summary>
public sealed record CategoryResponse(Guid Id, string Name, CategoryGroup Group, int DisplayOrder);

public sealed record AdminCategoryResponse(Guid Id, string Name, CategoryGroup Group, int DisplayOrder, bool IsActive);

/// <summary>Création ou modification d'une catégorie.</summary>
public sealed record SaveCategoryRequest(string Name, CategoryGroup Group, int DisplayOrder, bool IsActive);
