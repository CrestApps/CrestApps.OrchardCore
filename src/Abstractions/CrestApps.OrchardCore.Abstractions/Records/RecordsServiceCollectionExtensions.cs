using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Records;

/// <summary>
/// Registration helpers for record links.
/// </summary>
public static class RecordsServiceCollectionExtensions
{
    /// <summary>
    /// Registers a source of records of one kind, and the <see cref="IRecordDirectory"/> that reads every source.
    /// </summary>
    /// <typeparam name="TSource">The source.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRecordSource<TSource>(this IServiceCollection services)
        where TSource : class, IRecordSource
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddRecordDirectory();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRecordSource, TSource>());

        return services;
    }

    /// <summary>
    /// Registers the <see cref="IRecordDirectory"/> once, for a feature that links to records without keeping any.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRecordDirectory(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IRecordDirectory, RecordDirectory>();

        return services;
    }

    /// <summary>
    /// Registers a kind of record link and its inverse, such as <c>Problem</c> and <c>Incident</c>, so people may link
    /// records with it. Registering a kind again keeps the first registration. The inverse is registered too, with
    /// <paramref name="inverseDisplayName"/>, unless it is registered on its own.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="kind">The kind, as stored; it never changes.</param>
    /// <param name="inverseKind">The kind the link has read from the other record; the kind itself when it reads the
    /// same both ways.</param>
    /// <param name="displayName">What people see for <paramref name="kind"/>.</param>
    /// <param name="inverseDisplayName">What people see for <paramref name="inverseKind"/>, or <see langword="null"/>
    /// for its name.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRecordLinkKind(this IServiceCollection services, string kind, string inverseKind, LocalizationSource displayName, LocalizationSource inverseDisplayName = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(inverseKind);

        kind = kind.Trim();
        inverseKind = inverseKind.Trim();

        return services.Configure<RecordLinkOptions>(options =>
        {
            if (!options.Kinds.TryGetValue(kind, out var existing) || existing.IsInverseOnly)
            {
                options.Kinds[kind] = new RecordLinkKind { Kind = kind, InverseKind = inverseKind, DisplayName = displayName ?? new LocalizationSource(kind) };
            }

            if (!options.Kinds.ContainsKey(inverseKind))
            {
                options.Kinds[inverseKind] = new RecordLinkKind { Kind = inverseKind, InverseKind = kind, DisplayName = inverseDisplayName ?? new LocalizationSource(inverseKind), IsInverseOnly = true };
            }
        });
    }

    /// <summary>
    /// Registers an observer of the record links people make and remove.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddRecordLinkObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IRecordLinkObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRecordLinkObserver, TObserver>());

        return services;
    }
}