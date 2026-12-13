using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;

namespace api.shippingVin.light.Validation;

/// <summary>
/// Filtre MVC global : valide chaque argument d'action pour lequel un IValidator&lt;T&gt; est enregistré.
/// En cas d'échec, lève une ValidationException traduite en 400 par le middleware d'erreurs.
/// </summary>
public sealed class ValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var services = context.HttpContext.RequestServices;

        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
            {
                continue;
            }

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (services.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var result = await validator.ValidateAsync(
                new ValidationContext<object>(argument),
                context.HttpContext.RequestAborted);

            if (!result.IsValid)
            {
                throw new ValidationException(result.Errors);
            }
        }

        await next();
    }
}
