using api.shippingVin.light.Storage;
using Microsoft.Extensions.Options;

namespace api.shippingVin.light.Tests.Storage;

/// <summary>Les URL de fichiers envoyées par les clients sont enregistrées sans l'adresse utilisée pour l'envoi.</summary>
public sealed class FileUrlsTests
{
    private const string Path = "/uploads/products/01a28678-8590-7baa-aacc-d24205c9e98b.jpg";

    [Theory]
    [InlineData("http://localhost:5096" + Path)]
    [InlineData("http://10.0.2.2:5046" + Path)]
    [InlineData("http://192.168.1.20:5046" + Path)]
    [InlineData(Path)]
    public void Stored_url_is_the_path_whatever_the_address_used_by_the_phone(string sent) =>
        Assert.Equal(Path, Urls("").ToStored(sent));

    [Fact]
    public void Stored_url_uses_the_configured_public_base_url() =>
        Assert.Equal("https://api.boitexpress.cm" + Path, Urls("https://api.boitexpress.cm/").ToStored("http://10.0.2.2:5046" + Path));

    [Fact]
    public void Private_document_url_keeps_its_api_path() =>
        Assert.Equal("/api/v1/files/private/abc.pdf", Urls("").ToStored("http://localhost:5096/api/v1/files/private/abc.pdf"));

    private static FileUrls Urls(string publicBaseUrl) =>
        new(Options.Create(new StorageOptions { PublicBaseUrl = publicBaseUrl }));
}
