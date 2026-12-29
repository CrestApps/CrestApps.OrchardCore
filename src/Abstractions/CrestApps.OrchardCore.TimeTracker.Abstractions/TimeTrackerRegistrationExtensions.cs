using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.TimeTracker;

/// <summary>
/// Registration helpers for modules that build on Time Tracker.
/// </summary>
public static class TimeTrackerRegistrationExtensions
{
    /// <summary>
    /// Registers a provider of what new time entries get when they don't say, such as a desk's stage or a person's work
    /// role.
    /// </summary>
    /// <typeparam name="TProvider">The provider.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddTimeEntryDefaultsProvider<TProvider>(this IServiceCollection services)
        where TProvider : class, ITimeEntryDefaultsProvider
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeEntryDefaultsProvider, TProvider>());

        return services;
    }

    /// <summary>
    /// Registers a rule that says whether the record time is logged on lets it be billed, such as a ticket marked no
    /// charge.
    /// </summary>
    /// <typeparam name="TRule">The rule.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddTimeEntryBillingRule<TRule>(this IServiceCollection services)
        where TRule : class, ITimeEntryBillingRule
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeEntryBillingRule, TRule>());

        return services;
    }

    /// <summary>
    /// Registers a rule that says who may log time on the records of a module.
    /// </summary>
    /// <typeparam name="TRule">The rule.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddTimeEntryRecordAccess<TRule>(this IServiceCollection services)
        where TRule : class, ITimeEntryRecordAccess
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeEntryRecordAccess, TRule>());

        return services;
    }

    /// <summary>
    /// Registers the source of time logged on records of a kind; the entry's source ref is the record, as
    /// <c>Kind:Id</c>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="recordKind">The kind of the record.</param>
    /// <param name="source">The source of its time entries.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddTimeEntryRecordSource(this IServiceCollection services, string recordKind, string source)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(recordKind);
        ArgumentException.ThrowIfNullOrEmpty(source);

        return services.Configure<TimeEntryRecordSourceOptions>(options => options.Sources[recordKind] = source);
    }

    /// <summary>
    /// Registers a lock on people's time, such as the approval of their periods.
    /// </summary>
    /// <typeparam name="TLock">The lock.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddTimeEntryLock<TLock>(this IServiceCollection services)
        where TLock : class, ITimeEntryLock
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeEntryLock, TLock>());

        return services;
    }

    /// <summary>
    /// Registers a check of each time entry the time tracker keeps.
    /// </summary>
    /// <typeparam name="TValidator">The validator.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddTimeEntryValidator<TValidator>(this IServiceCollection services)
        where TValidator : class, ITimeEntryValidator
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeEntryValidator, TValidator>());

        return services;
    }
}
