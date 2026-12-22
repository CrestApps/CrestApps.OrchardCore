using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// A source of the quantity of an agreement's recurring line, read on the billing day and frozen on the invoice line
/// (plan M09 D rule 6), such as the account's contact count. Modules register theirs with
/// <c>AddAdditionQuantitySource</c>.
/// </summary>
public interface IAdditionQuantitySource
{
    /// <summary>
    /// Gets the source's kind, kept on the line, such as <c>AccountContacts</c>.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    [JsonIgnore]
    LocalizationSource DisplayName { get; }

    /// <summary>
    /// Reads the quantity for an agreement on a day.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="date">The day, in the agreement's time zone.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The quantity, or <see langword="null"/> when it can't be told; that line alone is then not billed.</returns>
    Task<decimal?> GetQuantityAsync(Agreement agreement, DateOnly date, CancellationToken cancellationToken = default);
}

/// <summary>
/// Registers addition quantity sources.
/// </summary>
public static class AdditionQuantitySourceExtensions
{
    /// <summary>
    /// Adds a quantity source for agreements' recurring lines.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAdditionQuantitySource<TSource>(this IServiceCollection services)
        where TSource : class, IAdditionQuantitySource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAdditionQuantitySource, TSource>());

        return services;
    }
}
