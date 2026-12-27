using admin.shippingVin.light.Api;
using admin.shippingVin.light.Auth;
using admin.shippingVin.light.Components;
using admin.shippingVin.light.Services;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;
using MudBlazor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices(options =>
{
    options.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomRight;
    options.SnackbarConfiguration.VisibleStateDuration = 6000;
    options.SnackbarConfiguration.PreventDuplicates = true;
});

// ---------- API (Refit, projet shared) ----------
// Adresse par environnement : Api:BaseUrl dans appsettings.{Environnement}.json (ou variable Api__BaseUrl).
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddBoitExpressApi(builder.Configuration);

// ---------- Authentification : JWT de l'API, session dans le navigateur ----------
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<ISessionStorage, BrowserSessionStorage>();
builder.Services.AddScoped<SessionStore>();
builder.Services.AddScoped<JwtAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<JwtAuthenticationStateProvider>());
builder.Services.AddScoped<AdminAuthService>();

builder.Services.AddScoped<ApiErrorHandler>();
builder.Services.AddScoped<PendingCountsState>();
builder.Services.AddScoped<admin.shippingVin.light.Realtime.AdminRealtime>(); // hub des commandes (alertes de paiement)
builder.Services.AddScoped<StoreDecisions>();
builder.Services.AddScoped<DriverDecisions>();
builder.Services.AddSingleton<admin.shippingVin.light.Api.ApiUrls>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();

// Les pages sont rendues dans le navigateur (circuit interactif) : c'est AuthorizeRouteView qui applique
// [Authorize(Roles = "Admin")], avec la session de l'onglet. La requête HTTP initiale ne sert que la coquille de
// l'application (aucune donnée) ; les données sont protégées par l'API, qui vérifie le rôle Admin à chaque appel.
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode()
    .AllowAnonymous();

app.Run();
