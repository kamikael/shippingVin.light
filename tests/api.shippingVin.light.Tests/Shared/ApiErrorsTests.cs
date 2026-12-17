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

    [Fact]
    public async Task FieldErrors_is_empty_for_non_validation_errors()
    {
        var conflict = await Problem(HttpStatusCode.Conflict, """{"title":"Stock insuffisant","errors":{"Stock":["x"]}}""");

        Assert.Empty(ApiErrors.FieldErrors(conflict));
        Assert.Empty(ApiErrors.FieldErrors(new NoConnectionException()));
        Assert.Equal("Stock insuffisant", ApiErrors.Describe(conflict));
    }
}
