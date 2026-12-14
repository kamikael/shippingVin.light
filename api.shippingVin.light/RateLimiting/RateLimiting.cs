using System.Threading.RateLimiting;
using api.shippingVin.light.Auth;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace api.shippingVin.light.RateLimiting;

public static class RateLimitPolicies
{
    /// <summary>Catalogue public (consultation sans compte).</summary>
    public const string Catalog = "catalog";
}

/// <summary>Section « RateLimiting:Catalog » : nombre de requêtes autorisées par fenêtre, par client.</summary>
public sealed class CatalogRateLimitOptions
{
    public const string SectionName = "RateLimiting:Catalog";

    public int PermitLimit { get; set; } = 120;
    public int WindowSeconds { get; set; } = 60;
}

public static class RateLimitingSetup
{
    /// <summary>
    /// Limite de débit du catalogue : fenêtre fixe par client. Un client connecté est compté par compte,
    /// un visiteur anonyme par adresse IP. Au-delà : 429 + en-tête Retry-After.
    /// </summary>
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CatalogRateLimitOptions>()
            .Bind(configuration.GetSection(CatalogRateLimitOptions.SectionName))
            .Validate(o => o.PermitLimit > 0 && o.WindowSeconds > 0, "RateLimiting:Catalog : valeurs strictement positives attendues.")
            .ValidateOnStart();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectionAsync;

            options.AddPolicy(RateLimitPolicies.Catalog, http =>
            {
                var limits = http.RequestServices.GetRequiredService<IOptions<CatalogRateLimitOptions>>().Value;
                return RateLimitPartition.GetFixedWindowLimiter(PartitionKey(http), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = limits.PermitLimit,
                    Window = TimeSpan.FromSeconds(limits.WindowSeconds),
                    QueueLimit = 0,
                });
            });
        });

        return services;
    }

    private static string PartitionKey(HttpContext http) =>
        http.User.GetUserIdOrNull() is { } userId
            ? $"user:{userId}"
            : $"ip:{http.Connection.RemoteIpAddress}";

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            http.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
        }

        var problems = http.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails =
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Trop de requêtes. Réessayez dans quelques instants.",
                Extensions = { ["code"] = "rate_limited" },
            },
        });
    }
}
