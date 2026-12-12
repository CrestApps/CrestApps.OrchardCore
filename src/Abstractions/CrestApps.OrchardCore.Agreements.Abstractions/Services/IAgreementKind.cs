using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// A kind of agreement, such as a retainer or a block of hours (plan M09 C). Agreements registers seven; a module adds
/// one with <c>AddAgreementKind</c>. An agreement or type of a kind nobody registered is refused.
/// </summary>
public interface IAgreementKind
{
    /// <summary>
    /// Gets the kind's name, kept on agreements, such as <c>Retainer</c>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the name people see.
    /// </summary>
    [JsonIgnore]
    LocalizationSource DisplayName { get; }

    /// <summary>
    /// Gets a description for the people who pick it.
    /// </summary>
    [JsonIgnore]
    LocalizationSource Description { get; }
}

/// <summary>
/// An agreement kind given by its name and texts.
/// </summary>
/// <param name="Name">The kind's name.</param>
/// <param name="DisplayName">The name people see.</param>
/// <param name="Description">A description.</param>
public sealed record AgreementKindDefinition(
    string Name,
    [property: System.Text.Json.Serialization.JsonIgnore] LocalizationSource DisplayName,
    [property: System.Text.Json.Serialization.JsonIgnore] LocalizationSource Description) : IAgreementKind;

/// <summary>
/// Registration helpers for modules that build on Agreements.
/// </summary>
public static class AgreementsRegistrationExtensions
{
    /// <summary>
    /// Adds an agreement kind.
    /// </summary>
    /// <typeparam name="TKind">The kind.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAgreementKind<TKind>(this IServiceCollection services)
        where TKind : class, IAgreementKind
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAgreementKind, TKind>());

        return services;
    }

    /// <summary>
    /// Adds a coverage subject filter: a kind of value of the work's subject coverage rules can name, such as a ticket's
    /// desk.
    /// </summary>
    /// <typeparam name="TFilter">The filter.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddCoverageSubjectFilter<TFilter>(this IServiceCollection services)
        where TFilter : class, ICoverageSubjectFilter
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICoverageSubjectFilter, TFilter>());

        return services;
    }

    /// <summary>
    /// Adds an agreement kind by its name and texts.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="name">The kind's name.</param>
    /// <param name="displayName">The name people see.</param>
    /// <param name="description">A description.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAgreementKind(this IServiceCollection services, string name, LocalizationSource displayName, LocalizationSource description)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrEmpty(name);

        services.AddSingleton<IAgreementKind>(new AgreementKindDefinition(name, displayName, description));

        return services;
    }
}
