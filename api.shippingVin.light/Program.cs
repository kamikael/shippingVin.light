using System.Text;
using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Data.Seed;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Observability;
using api.shippingVin.light.OpenApi;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Payments;
using api.shippingVin.light.RateLimiting;
using api.shippingVin.light.Realtime;
using api.shippingVin.light.Settings;
using api.shippingVin.light.Storage;
using api.shippingVin.light.Stores;
using api.shippingVin.light.Validation;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Storage;
using shared.shippingVin.light.Validation;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Serilog;

// Logger provisoire : un plantage au démarrage (configuration, base) est journalisé lui aussi.
LoggingSetup.CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // ---------- Journalisation (Serilog : console + fichier journalier JSON, 14 jours) ----------
    builder.AddAppLogging();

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

            // SignalR (WebSocket) : le jeton arrive dans l'URL du hub, pas dans l'en-tête.
            options.Events = new JwtBearerEvents { OnMessageReceived = OrdersHub.ReadTokenFromQuery };
        });

    builder.Services.AddAuthorization();
    builder.Services.AddScoped<TokenService>();
    builder.Services.AddScoped<AccountService>();
    builder.Services.AddScoped<OrderService>();
    builder.Services.AddHostedService<OrderExpirationWorker>(); // expirations : toutes les minutes

    // ---------- Paiements Mobile Money (Notch Pay ; clés : user-secrets / variables d'environnement) ----------
    builder.Services.Configure<NotchPayOptions>(builder.Configuration.GetSection(NotchPayOptions.SectionName));
    builder.Services.AddHttpClient<IPaymentProvider, NotchPayProvider>(client => client.Timeout = TimeSpan.FromSeconds(30));
    builder.Services.AddScoped<PaymentService>();
    builder.Services.AddScoped<api.shippingVin.light.Drivers.DriverService>();
    builder.Services.AddScoped<api.shippingVin.light.Drivers.MissionService>();
    builder.Services.AddScoped<api.shippingVin.light.Customers.CustomerReportQueries>();
    builder.Services.AddHostedService<PaymentVerificationWorker>(); // filet de sécurité : toutes les minutes

    // ---------- Temps réel (SignalR) ----------
    builder.Services.AddSignalR();
    builder.Services.AddSingleton<SignalROrderNotifier>();

    // ---------- Notifications push (Firebase Cloud Messaging, app fermée ou en arrière-plan) ----------
    // Compte de service : Firebase:ServiceAccountPath (ou ServiceAccountJson) dans les user-secrets, jamais dans Git.
    builder.Services.Configure<api.shippingVin.light.Push.FirebaseOptions>(builder.Configuration.GetSection(api.shippingVin.light.Push.FirebaseOptions.SectionName));
    builder.Services.AddSingleton<api.shippingVin.light.Push.PushQueue>();
    builder.Services.AddSingleton<api.shippingVin.light.Push.IPushService, api.shippingVin.light.Push.PushService>();
    builder.Services.AddSingleton(api.shippingVin.light.Push.PushSetup.CreateSender);
    builder.Services.AddHostedService<api.shippingVin.light.Push.PushDispatcher>();
    builder.Services.AddSingleton<api.shippingVin.light.Push.PushOrderNotifier>();
    builder.Services.AddScoped<api.shippingVin.light.Devices.DeviceService>();
    // Commandes : temps réel (app ouverte) puis push (app fermée).
    builder.Services.AddSingleton<IOrderNotifier>(sp => new api.shippingVin.light.Push.CompositeOrderNotifier(
        sp.GetRequiredService<SignalROrderNotifier>(), sp.GetRequiredService<api.shippingVin.light.Push.PushOrderNotifier>()));
    builder.Services.AddSingleton<IAdminFeed, SignalRAdminFeed>();
    builder.Services.AddScoped<api.shippingVin.light.Offers.StoreOfferService>();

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
    builder.Services.AddSingleton<IStoreDecisionNotifier, PushStoreDecisionNotifier>(); // magasin validé ou refusé : push au gérant

    // ---------- MVC, validation, erreurs ----------
    builder.Services.AddApiRateLimiting(builder.Configuration);

    builder.Services.AddValidatorsFromAssemblyContaining<Program>();
    // Validateurs partagés (commandes, paiements) : mêmes règles dans l'app ; indicatif lu dans la section « Phone ».
    builder.Services.AddValidatorsFromAssemblyContaining<CreateOrderRequestValidator>();
    builder.Services.AddScoped<IValidator<CreateOrderRequest>>(sp =>
        new CreateOrderRequestValidator(sp.GetRequiredService<IOptions<PhoneOptions>>().Value.DefaultCountryCode));
    builder.Services.AddScoped<IValidator<InitiatePaymentRequest>>(sp =>
        new InitiatePaymentRequestValidator(sp.GetRequiredService<IOptions<PhoneOptions>>().Value.DefaultCountryCode));
    builder.Services.AddControllers(options => options.Filters.Add<ValidationFilter>())
        .ConfigureApiBehaviorOptions(options => options.InvalidModelStateResponseFactory = InvalidRequestResponse.Create);
    builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        // Identifiant à communiquer au support : c'est le RequestId des logs.
        context.ProblemDetails.Extensions["requestId"] = context.HttpContext.TraceIdentifier);
    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

    // ---------- OpenAPI / Swagger ----------
    builder.Services.AddOpenApi(options => options.AddDocumentTransformer<BearerSecuritySchemeTransformer>());

    var app = builder.Build();

    await app.MigrateDevelopmentDatabaseAsync();
    await app.SeedAdminAsync();
    await app.SeedDemoDataAsync(); // jeu de démo : DemoData:Enabled + DemoData:Password (Development uniquement)

    app.UseAppRequestLogging(); // en tête : voit le code final, y compris les 500 du gestionnaire d'erreurs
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

        // Erreur volontaire pour vérifier la chaîne de logs (Development uniquement) :
        // la réponse 500 donne un requestId, à retrouver dans logs/api-AAAAMMJJ.json.
        app.MapGet("/api/v1/dev/erreur-test", IResult () =>
            throw new InvalidOperationException("Erreur de test provoquée volontairement (GET /api/v1/dev/erreur-test)."))
            .ExcludeFromDescription();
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
    app.UseRequestLogContext(); // UtilisateurId connu à partir d'ici
    app.UseAuthorization();
    app.UseRateLimiter(); // après l'authentification : un client connecté est limité par compte, un anonyme par IP

    app.MapControllers();
    app.MapHub<OrdersHub>(HubEvents.HubPath);

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException) // HostAbortedException : outils EF (dotnet ef), pas une erreur
{
    Log.Fatal(ex, "L'API s'est arrêtée sur une erreur au démarrage.");
    throw;
}
finally
{
    Log.CloseAndFlush();
}
