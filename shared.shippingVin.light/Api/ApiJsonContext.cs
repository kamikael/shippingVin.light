using System.Text.Json;
using System.Text.Json.Serialization;
using shared.shippingVin.light.Cart;
using shared.shippingVin.light.Contracts.Admin;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Cities;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Devices;
using shared.shippingVin.light.Contracts.Files;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Contracts.Products;
using shared.shippingVin.light.Contracts.Settings;
using shared.shippingVin.light.Contracts.Stores;

namespace shared.shippingVin.light.Api;

/// <summary>
/// Sérialisation JSON générée à la compilation pour tous les DTO échangés avec l'API (sans réflexion :
/// compatible avec le trimming de l'app mobile). Même format que l'API : camelCase, enums en texte.
/// Règle : tout nouveau DTO d'une interface Refit s'ajoute ici (un test le vérifie).
/// </summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
// Admin
[JsonSerializable(typeof(PendingCountsResponse))]
// Auth
[JsonSerializable(typeof(RegisterRequest))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(RefreshTokenRequest))]
[JsonSerializable(typeof(LogoutRequest))]
[JsonSerializable(typeof(UpdateProfileRequest))]
[JsonSerializable(typeof(SetCityRequest))]
[JsonSerializable(typeof(UserProfileResponse))]
[JsonSerializable(typeof(AuthResponse))]
// Catégories, villes, paramètres
[JsonSerializable(typeof(IReadOnlyList<CategoryResponse>))]
[JsonSerializable(typeof(IReadOnlyList<AdminCategoryResponse>))]
[JsonSerializable(typeof(AdminCategoryResponse))]
[JsonSerializable(typeof(SaveCategoryRequest))]
[JsonSerializable(typeof(ReorderCategoriesRequest))]
[JsonSerializable(typeof(IReadOnlyList<CityResponse>))]
[JsonSerializable(typeof(IReadOnlyList<AdminCityResponse>))]
[JsonSerializable(typeof(AdminCityResponse))]
[JsonSerializable(typeof(SaveCityRequest))]
[JsonSerializable(typeof(PlatformSettingsResponse))]
[JsonSerializable(typeof(UpdatePlatformSettingsRequest))]
[JsonSerializable(typeof(IReadOnlyList<PaymentMethodResponse>))]
[JsonSerializable(typeof(SupportContactResponse))]
[JsonSerializable(typeof(RegisterDeviceRequest))]
// Fichiers
[JsonSerializable(typeof(FileUploadResponse))]
// Magasins
[JsonSerializable(typeof(RegisterStoreRequest))]
[JsonSerializable(typeof(UpdateStoreProfileRequest))]
[JsonSerializable(typeof(UpdateOpeningHoursRequest))]
[JsonSerializable(typeof(SetAcceptingOrdersRequest))]
[JsonSerializable(typeof(SubmitStoreDocumentRequest))]
[JsonSerializable(typeof(StoreProfileResponse))]
[JsonSerializable(typeof(StoreSummaryResponse))]
[JsonSerializable(typeof(PagedResponse<StoreSummaryResponse>))]
[JsonSerializable(typeof(AdminStoresResponse))]
[JsonSerializable(typeof(AdminStoreDetailResponse))]
[JsonSerializable(typeof(RejectStoreRequest))]
// Accueil
[JsonSerializable(typeof(CatalogSearchResponse))]
[JsonSerializable(typeof(IReadOnlyList<StoreOfferCard>))]
[JsonSerializable(typeof(SaveStoreOfferRequest))]
[JsonSerializable(typeof(MyStoreOfferResponse))]
[JsonSerializable(typeof(AdminOffersResponse))]
[JsonSerializable(typeof(AdminOfferListItem))]
[JsonSerializable(typeof(RejectOfferRequest))]
// Panier enregistré sur le téléphone (Preferences)
[JsonSerializable(typeof(CartSnapshot))]
// Adresses
// Commandes
[JsonSerializable(typeof(CreateOrderRequest))]
[JsonSerializable(typeof(CancelOrderRequest))]
[JsonSerializable(typeof(RejectOrderRequest))]
[JsonSerializable(typeof(ChangePaymentMethodRequest))]
[JsonSerializable(typeof(InitiatePaymentRequest))]
[JsonSerializable(typeof(InitiatePaymentResponse))]
[JsonSerializable(typeof(PaymentStatusChangedEvent))]
[JsonSerializable(typeof(PaymentAlertEvent))]
[JsonSerializable(typeof(OrderStatusChangedEvent))]
[JsonSerializable(typeof(NewOrderEvent))]
[JsonSerializable(typeof(MissionOfferedEvent))]
[JsonSerializable(typeof(MissionWithdrawnEvent))]
[JsonSerializable(typeof(UpdateDeliveryLocationRequest))]
[JsonSerializable(typeof(OrderResponse))]
[JsonSerializable(typeof(OrderReceiptResponse))]
[JsonSerializable(typeof(StoreOrderListResponse))]
[JsonSerializable(typeof(StoreOrderDetailResponse))]
[JsonSerializable(typeof(StoreDashboardResponse))]
[JsonSerializable(typeof(AdminOrdersResponse))]
[JsonSerializable(typeof(RegisterDriverRequest))]
[JsonSerializable(typeof(SubmitDriverDocumentRequest))]
[JsonSerializable(typeof(SetDriverPhotoRequest))]
[JsonSerializable(typeof(SetDriverAvailabilityRequest))]
[JsonSerializable(typeof(DriverProfileResponse))]
[JsonSerializable(typeof(DriverSummaryResponse))]
[JsonSerializable(typeof(AdminDriversResponse))]
[JsonSerializable(typeof(AdminDriverDetailResponse))]
[JsonSerializable(typeof(RejectDriverRequest))]
[JsonSerializable(typeof(DriverChangedEvent))]
[JsonSerializable(typeof(RecordCashRemittanceRequest))]
[JsonSerializable(typeof(DriverMissionsResponse))]
[JsonSerializable(typeof(MissionDetailResponse))]
[JsonSerializable(typeof(DeliverMissionRequest))]
[JsonSerializable(typeof(FailMissionRequest))]
[JsonSerializable(typeof(AbandonMissionRequest))]
[JsonSerializable(typeof(PagedResponse<shared.shippingVin.light.Contracts.Customers.AdminCustomerReportItem>))]
[JsonSerializable(typeof(AdminOrderDetailResponse))]
[JsonSerializable(typeof(PagedResponse<OrderSummaryResponse>))]
// Produits
[JsonSerializable(typeof(CreateProductRequest))]
[JsonSerializable(typeof(UpdateProductRequest))]
[JsonSerializable(typeof(AdjustStockRequest))]
[JsonSerializable(typeof(SetProductActiveRequest))]
[JsonSerializable(typeof(AddProductPhotoRequest))]
[JsonSerializable(typeof(ReorderProductPhotosRequest))]
[JsonSerializable(typeof(StoreProductResponse))]
[JsonSerializable(typeof(PagedResponse<StoreProductListItem>))]
[JsonSerializable(typeof(DeleteProductResponse))]
[JsonSerializable(typeof(PagedResponse<ProductSummaryResponse>))]
[JsonSerializable(typeof(ProductDetailResponse))]
public sealed partial class ApiJsonContext : JsonSerializerContext;
