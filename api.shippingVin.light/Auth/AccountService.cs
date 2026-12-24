using shared.shippingVin.light.Validation;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Errors;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace api.shippingVin.light.Auth;

/// <summary>Données d'un nouveau compte, déjà validées par FluentValidation.</summary>
public sealed record NewAccount(string FullName, string Email, string PhoneNumber, string Password, DateOnly? DateOfBirth = null);

/// <summary>
/// Création de compte commune à toutes les inscriptions (client, magasin, livreur) :
/// unicité du téléphone et de l'e-mail, création Identity + rôle, et données liées (ex. le magasin)
/// dans une seule transaction.
/// </summary>
public sealed class AccountService(AppDbContext db, UserManager<AppUser> userManager, IOptions<PhoneOptions> phoneOptions)
{
    public string NormalizePhone(string raw) =>
        PhoneNumbers.TryNormalize(raw, phoneOptions.Value.DefaultCountryCode, out var phone)
            ? phone
            : throw new ValidationException([new ValidationFailure("PhoneNumber", "Numéro de téléphone invalide.")]);

    /// <param name="createLinkedData">Appelé dans la transaction, après la création du compte (ex. ajouter le magasin).</param>
    public async Task<AppUser> CreateAsync(
        NewAccount account,
        string role,
        Func<AppUser, Task>? createLinkedData,
        CancellationToken cancellationToken)
    {
        var phone = NormalizePhone(account.PhoneNumber);
        var email = account.Email.Trim();

        if (await db.Users.AnyAsync(u => u.PhoneNumber == phone, cancellationToken))
        {
            throw ApiException.Conflict("Ce numéro de téléphone est déjà utilisé.", "phone_taken");
        }

        if (await userManager.FindByEmailAsync(email) is not null)
        {
            throw ApiException.Conflict("Cette adresse e-mail est déjà utilisée.", "email_taken");
        }

        var user = new AppUser
        {
            FullName = account.FullName.Trim(),
            Email = email,
            PhoneNumber = phone,
            DateOfBirth = account.DateOfBirth
        };
        user.UserName = user.Id.ToString();

        // Stratégie de reconnexion Npgsql : une transaction manuelle doit passer par ExecuteAsync.
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            ThrowIfFailed(await userManager.CreateAsync(user, account.Password));
            ThrowIfFailed(await userManager.AddToRoleAsync(user, role));

            if (createLinkedData is not null)
            {
                await createLinkedData(user);
                await db.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        });

        return user;
    }

    /// <summary>Erreurs Identity (mot de passe trop faible, e-mail en double…) → 400 détaillé par champ.</summary>
    public static void ThrowIfFailed(IdentityResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        throw new ValidationException(result.Errors.Select(e => new ValidationFailure(FieldFor(e.Code), e.Description)
        {
            ErrorCode = e.Code
        }));
    }

    private static string FieldFor(string identityErrorCode) => identityErrorCode switch
    {
        _ when identityErrorCode.StartsWith("Password", StringComparison.Ordinal) => "Password",
        _ when identityErrorCode.Contains("Email", StringComparison.Ordinal) => "Email",
        _ => string.Empty
    };
}
