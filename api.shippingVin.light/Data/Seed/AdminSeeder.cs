using api.shippingVin.light.Data.Identity;
using Microsoft.AspNetCore.Identity;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Data.Seed;

/// <summary>Identifiants du compte administrateur de départ (section « SeedAdmin », hors du code).</summary>
public class SeedAdminOptions
{
    public const string SectionName = "SeedAdmin";

    public string? Email { get; set; }
    public string? Password { get; set; }
    public string FullName { get; set; } = "Administrateur";
    public string? PhoneNumber { get; set; }
}

/// <summary>
/// Crée le compte administrateur de départ au démarrage, s'il n'existe pas encore.
/// Les rôles, eux, sont insérés par la migration (HasData dans AppRoleConfiguration).
/// Le mot de passe n'est jamais dans le code ni dans une migration : il vient de la configuration.
/// </summary>
public static class AdminSeeder
{
    public static async Task SeedAdminAsync(this WebApplication app)
    {
        var options = app.Configuration.GetSection(SeedAdminOptions.SectionName).Get<SeedAdminOptions>();
        var logger = app.Logger;

        if (string.IsNullOrWhiteSpace(options?.Email) || string.IsNullOrWhiteSpace(options.Password))
        {
            logger.LogInformation("SeedAdmin non configuré : aucun compte administrateur créé.");
            return;
        }

        using var scope = app.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        var admin = await userManager.FindByEmailAsync(options.Email);
        if (admin is null)
        {
            admin = new AppUser
            {
                UserName = options.Email,
                Email = options.Email,
                EmailConfirmed = true,
                FullName = options.FullName,
                PhoneNumber = options.PhoneNumber,
                PhoneNumberConfirmed = options.PhoneNumber is not null
            };

            var created = await userManager.CreateAsync(admin, options.Password);
            if (!created.Succeeded)
            {
                throw new InvalidOperationException(
                    "Création du compte administrateur impossible : " +
                    string.Join(" ; ", created.Errors.Select(e => e.Description)));
            }

            logger.LogInformation("Compte administrateur de départ créé : {Email}", options.Email);
        }

        var adminRole = UserRole.Admin.ToString();
        if (!await userManager.IsInRoleAsync(admin, adminRole))
        {
            var added = await userManager.AddToRoleAsync(admin, adminRole);
            if (!added.Succeeded)
            {
                throw new InvalidOperationException(
                    "Attribution du rôle Admin impossible : " +
                    string.Join(" ; ", added.Errors.Select(e => e.Description)));
            }
        }
    }
}
