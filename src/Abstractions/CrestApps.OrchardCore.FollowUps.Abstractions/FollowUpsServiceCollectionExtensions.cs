using System.Text.RegularExpressions;
using CrestApps.OrchardCore.FollowUps.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.FollowUps;

/// <summary>
/// Registers what other modules add to follow-ups.
/// </summary>
public static partial class FollowUpsServiceCollectionExtensions
{
    /// <summary>
    /// Registers a kind of follow-up and the handler that sends its steps, such as a proposal follow-up. Registering a
    /// name again replaces it.
    /// </summary>
    /// <typeparam name="THandler">The handler.</typeparam>
    /// <param name="services">The services.</param>
    /// <param name="name">The kind's stored name, a follow-up's <c>Kind</c>; it never changes. Letters, digits,
    /// underscores and hyphens.</param>
    /// <param name="configure">Sets what people see, the default schedule and the default send window.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddFollowUpKind<THandler>(this IServiceCollection services, string name, Action<FollowUpKind> configure = null)
        where THandler : class, IFollowUpKindHandler
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<THandler>();

        return AddKind(services, name, typeof(THandler), configure);
    }

    /// <summary>
    /// Registers a kind of follow-up without a handler: its steps only start the Follow-up Due workflow event and the
    /// observers, so a workflow decides what each step sends. They wait while the Workflows feature is off, unless an observer
    /// says it sends them (<see cref="IFollowUpObserver.SendsStepsOf"/>).
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="name">The kind's stored name; it never changes. Letters, digits, underscores and hyphens.</param>
    /// <param name="configure">Sets what people see, the default schedule and the default send window.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddFollowUpKind(this IServiceCollection services, string name, Action<FollowUpKind> configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        return AddKind(services, name, null, configure);
    }

    /// <summary>
    /// Registers an observer of follow-up changes.
    /// </summary>
    /// <typeparam name="TObserver">The observer.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddFollowUpObserver<TObserver>(this IServiceCollection services)
        where TObserver : class, IFollowUpObserver
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IFollowUpObserver, TObserver>());

        return services;
    }

    /// <summary>
    /// Gets whether a text can be the name of a kind: letters, digits, underscores and hyphens, at most 100 characters.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public static bool IsValidKindName(string name)
        => !string.IsNullOrEmpty(name) && name.Length <= 100 && KindNamePattern().IsMatch(name);

    private static IServiceCollection AddKind(IServiceCollection services, string name, Type handlerType, Action<FollowUpKind> configure)
    {
        if (!IsValidKindName(name))
        {
            throw new ArgumentException($"'{name}' can't be the name of a follow-up kind: use letters, digits, underscores and hyphens.", nameof(name));
        }

        return services.Configure<FollowUpKindOptions>(options =>
        {
            var kind = new FollowUpKind
            {
                Name = name,
                HandlerType = handlerType,
            };

            configure?.Invoke(kind);
            kind.Name = name;
            kind.HandlerType = handlerType;
            options.Kinds[name] = kind;
        });
    }

    [GeneratedRegex("^[A-Za-z0-9_-]+$")]
    private static partial Regex KindNamePattern();
}
