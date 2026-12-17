using CommunityToolkit.Mvvm.ComponentModel;
using mobile.shippingVin.light.Services;
using shared.shippingVin.light.Api;

namespace mobile.shippingVin.light.ViewModels;

/// <summary>
/// Base des ViewModels : état « occupé » et appels API protégés.
/// <c>var cities = await RunAsync(() => _referenceData.GetCitiesAsync());</c> — en cas d'erreur : message affiché,
/// <see cref="ErrorMessage"/> renseigné, résultat par défaut renvoyé ; jamais d'exception jusqu'à l'écran.
/// </summary>
public abstract partial class ViewModelBase(IApiErrorPresenter errors) : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    public partial bool IsBusy { get; set; }

    /// <summary>Dernière erreur, à afficher dans la page (état vide avec « Réessayer »).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? ErrorMessage { get; set; }

    public bool IsNotBusy => !IsBusy;

    public bool HasError => ErrorMessage is not null;

    protected async Task<T?> RunAsync<T>(Func<Task<T>> call)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            return await call();
        }
        catch (Exception ex) when (ApiErrors.IsCancellation(ex) || ApiErrors.Describe(ex) is not null)
        {
            ErrorMessage = await errors.ShowAsync(ex);
            return default;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Envoi d'un formulaire : comme <see cref="RunAsync{T}(Func{Task{T}})"/>, mais <paramref name="handle"/> traite
    /// d'abord l'erreur (ex. erreurs de validation affichées sous les champs) ; s'il renvoie false, message général.
    /// </summary>
    protected async Task<T?> SubmitAsync<T>(Func<Task<T>> call, Func<Exception, bool> handle)
    {
        IsBusy = true;
        ErrorMessage = null;
        try
        {
            return await call();
        }
        catch (Exception ex) when (ApiErrors.IsCancellation(ex) || ApiErrors.Describe(ex) is not null)
        {
            if (!ApiErrors.IsCancellation(ex) && !handle(ex))
            {
                ErrorMessage = await errors.ShowAsync(ex);
            }

            return default;
        }
        finally
        {
            IsBusy = false;
        }
    }

    protected async Task<bool> RunAsync(Func<Task> call) =>
        await RunAsync(async () =>
        {
            await call();
            return true;
        });
}
