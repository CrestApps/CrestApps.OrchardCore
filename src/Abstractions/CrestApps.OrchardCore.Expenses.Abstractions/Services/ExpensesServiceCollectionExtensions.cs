using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Expenses.Services;

/// <summary>
/// Registers the extension points of Expenses.
/// </summary>
public static class ExpensesServiceCollectionExtensions
{
    /// <summary>
    /// Adds an expense observer.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddExpenseObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IExpenseObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IExpenseObserver, TObserver>());

        return services;
    }
}
