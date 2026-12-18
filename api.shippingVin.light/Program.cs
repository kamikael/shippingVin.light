using System.Text;
using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Data.Seed;
using api.shippingVin.light.Errors;
using api.shippingVin.light.OpenApi;
using api.shippingVin.light.RateLimiting;
using api.shippingVin.light.Settings;
using api.shippingVin.light.Storage;
using api.shippingVin.light.Stores;
using api.shippingVin.light.Validation;
using shared.shippingVin.light.Storage;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// ---------- Base de données ----------
// PostgreSQL par défaut (production) ; SQLite en développement (Database:Provider, appsettings.Development.json).
builder.AddAppDatabase();

builder.Services.AddSingleton(TimeProvider.System);

// ---------- Identity ----------
builder.Services
    .AddIdentityCore<AppUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireUppercase = false;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddRoles<AppRole>()
    .AddEntityFrameworkStores<AppDbContext>();

// ---------- JWT ----------
builder.Services.AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .Validate(o => Encoding.UTF8.GetByteCount(o.SigningKey) >= 32,
        "Jwt:SigningKey manquante ou trop courte (32 octets minimum). En local : dotnet user-secrets set \"Jwt:SigningKey\" \"...\"")
    .ValidateOnStart();

var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = AuthClaims.Name,
            RoleClaimType = AuthClaims.Role
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<AccountService>();

// ---------- Paramètres de la plateforme (cache mémoire vidé à chaque modification) ----------
builder.Services.AddMemoryCache();
builder.Services.AddScoped<ISettingsService, SettingsService>();

// ---------- Règles métier configurables ----------
builder.Services.Configure<PhoneOptions>(builder.Configuration.GetSection(PhoneOptions.SectionName));

// ---------- Stockage des fichiers ----------
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.AddSingleton<LocalFileStorage>();
builder.Services.AddSingleton<IFileStorage>(sp => sp.GetRequiredService<LocalFileStorage>()); // stockage cloud plus tard : changer cette ligne
builder.Services.AddSingleton<UploadProcessor>();
builder.Services.AddSingleton<FileUrls>();
builder.Services.AddSingleton<IStoreDecisionNotifier, LoggingStoreDecisionNotifier>(); // SHIP-64 : notifications réelles

// ---------- MVC, validation, erreurs ----------
builder.Services.AddApiRateLimiting(builder.Configuration);

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddControllers(options => options.Filters.Add<ValidationFilter>())
    .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = InvalidRequestResponse.Create);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// ---------- OpenAPI / Swagger ----------
builder.Services.AddOpenApi(options => options.AddDocumentTransformer<BearerSecuritySchemeTransformer>());

var app = builder.Build();

await app.MigrateDevelopmentDatabaseAsync();
await app.SeedAdminAsync();
await app.SeedDemoDataAsync(); // jeu de démo : DemoData:Enabled + DemoData:Password (Development uniquement)

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "BOIT EXPRESS API v1");
        options.DocumentTitle = "BOIT EXPRESS API";
    });
}

app.UseHttpsRedirection();

// Fichiers publics (wwwroot/uploads), servis en lecture seule avec cache long : un nom n'est jamais réutilisé.
// Les documents privés sont hors de ce dossier et passent par GET /api/v1/files/private/{id} (admin).
var storageOptions = app.Services.GetRequiredService<IOptions<StorageOptions>>().Value;
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(app.Services.GetRequiredService<LocalFileStorage>().PublicRootPath),
    RequestPath = storageOptions.RequestPath,
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers.XContentTypeOptions = "nosniff";
        ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    }
});

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter(); // après l'authentification : un client connecté est limité par compte, un anonyme par IP

app.MapControllers();

app.Run();
