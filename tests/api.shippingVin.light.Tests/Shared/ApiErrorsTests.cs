using System.Net;
using System.Text;
using Refit;
using shared.shippingVin.light.Api;

namespace api.shippingVin.light.Tests.Shared;

public sealed class ApiErrorsTests
{
    private static async Task<ApiException> Problem(HttpStatusCode status, string json)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "http://localhost/api/v1/store/products");
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/problem+json"),
            RequestMessage = request,
        };
        return await ApiException.Create(request, HttpMethod.Post, response, new RefitSettings());
    }

    [Fact]
    public async Task FieldErrors_maps_each_field_to_its_first_message_case_insensitively()
    {
        var ex = await Problem(HttpStatusCode.BadRequest, """
            {"title":"Requête invalide","errors":{
              "Price":["Le prix doit être supérieur à 0.","Autre"],
              "PromoPrice":["Le prix promo doit être inférieur au prix."]}}
            """);

        var errors = ApiErrors.FieldErrors(ex);

        Assert.Equal(2, errors.Count);
        Assert.Equal("Le prix doit être supérieur à 0.", errors["price"]);
        Assert.Equal("Le prix promo doit être inférieur au prix.", errors["PromoPrice"]);
        Assert.Contains("Le prix doit être supérieur à 0.", ApiErrors.Describe(ex));
    }

    /// <summary>Refit 18 emballe les erreurs survenues avant la réponse : elles doivent être reconnues quand même.</summary>
    private static ApiRequestException Wrapped(Exception inner)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "http://localhost:7219/api/v1/admin/pending-counts");
        return new ApiRequestException(request, HttpMethod.Get, new RefitSettings(), inner);
    }

    [Fact]
    public void Wrapped_unreachable_server_is_described()
    {
        var refused = Wrapped(new HttpRequestException("No connection could be made because the target machine actively refused it."));

        Assert.Equal(ApiErrors.Unreachable, ApiErrors.Describe(refused));
        Assert.True(ApiErrors.IsNetworkError(refused));
        Assert.False(ApiErrors.IsCancellation(refused));
    }

    [Fact]
    public void Wrapped_platform_socket_error_is_a_network_error_not_a_crash()
    {
        // Android : AndroidMessageHandler remonte une exception Java (« Socket closed »), ni HttpRequestException ni IOException.
        var socketClosed = Wrapped(new InvalidOperationException("Socket closed"));

        Assert.Equal(ApiErrors.Unreachable, ApiErrors.Describe(socketClosed));
        Assert.True(ApiErrors.IsNetworkError(socketClosed));
        Assert.False(ApiErrors.IsCancellation(socketClosed));
    }

    [Fact]
    public void Wrapped_missing_connection_is_described()
    {
        var offline = Wrapped(new NoConnectionException());

        Assert.Equal(ApiErrors.NoConnection, ApiErrors.Describe(offline));
        Assert.True(ApiErrors.IsNetworkError(offline));
    }

    [Fact]
    public void Wrapped_cancellation_is_a_cancellation_but_a_timeout_is_not()
    {
        var cancelled = Wrapped(new TaskCanceledException());
        var timeout = Wrapped(new TaskCanceledException("timeout", new TimeoutException()));

        Assert.True(ApiErrors.IsCancellation(cancelled));
        Assert.False(ApiErrors.IsNetworkError(cancelled));
        Assert.False(ApiErrors.IsCancellation(timeout));
        Assert.Equal(ApiErrors.Timeout, ApiErrors.Describe(timeout));
        Assert.True(ApiErrors.IsNetworkError(timeout));
    }

    [Fact]
    public async Task Server_errors_are_not_network_errors()
    {
        var conflict = await Problem(HttpStatusCode.Conflict, """{"title":"Déjà validé"}""");

        Assert.False(ApiErrors.IsNetworkError(conflict));
        Assert.Same(conflict, ApiErrors.Unwrap(conflict));
    }

    [Fact]
    public async Task FieldErrors_is_empty_for_non_validation_errors()
    {
        var conflict = await Problem(HttpStatusCode.Conflict, """{"title":"Stock insuffisant","errors":{"Stock":["x"]}}""");

        Assert.Empty(ApiErrors.FieldErrors(conflict));
        Assert.Empty(ApiErrors.FieldErrors(new NoConnectionException()));
        Assert.Equal("Stock insuffisant", ApiErrors.Describe(conflict));
    }
}
