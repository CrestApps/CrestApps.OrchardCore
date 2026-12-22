using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Says in words what an amendment changed of the part a module keeps in an agreement's <c>Properties</c>, such as
/// "Collected: by hand → automatically". Without one for a part, an amendment only says that other terms changed: what the
/// part holds is never shown. Register it with <see cref="AgreementPartDescriberExtensions.AddAgreementPartDescriber{TDescriber}"/>.
/// </summary>
public interface IAgreementPartDescriber
{
    /// <summary>
    /// Gets the part's name in the agreement's <c>Properties</c>: its type's name, when it is kept with <c>Put</c>.
    /// </summary>
    string PartName { get; }

    /// <summary>
    /// Gets whether an agreement copied as a new draft gets the part too, as it does unless this says otherwise. A renewal
    /// always keeps it.
    /// </summary>
    bool IsCopied
        => true;

    /// <summary>
    /// Describes what changed of the part. It is called only when something did.
    /// </summary>
    /// <param name="before">A copy of the agreement before the change; it may not have the part.</param>
    /// <param name="after">A copy of the agreement after it; it may not have the part.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The changes, each a text to show to the staff; none to say only that other terms changed.</returns>
    Task<IReadOnlyList<AgreementPartChange>> DescribeAsync(Agreement before, Agreement after, CancellationToken cancellationToken = default);
}

/// <summary>
/// One change of a module's part of an agreement, in words.
/// </summary>
/// <param name="Text">The text, in the language of the site: "Collected: by hand → automatically".</param>
/// <param name="IsMoney">Whether it tells a price, cost or another amount of money, which only users with
/// <see cref="AgreementsPermissions.ViewAgreementFinancials"/> may see.</param>
public sealed record AgreementPartChange(string Text, bool IsMoney = false);

/// <summary>
/// Registers <see cref="IAgreementPartDescriber"/>s.
/// </summary>
public static class AgreementPartDescriberExtensions
{
    /// <summary>
    /// Adds a describer of a module's part of an agreement.
    /// </summary>
    /// <typeparam name="TDescriber">The describer.</typeparam>
    /// <param name="services">The service collection.</param>
    /// <returns>The service collection.</returns>
    public static IServiceCollection AddAgreementPartDescriber<TDescriber>(this IServiceCollection services)
        where TDescriber : class, IAgreementPartDescriber
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAgreementPartDescriber, TDescriber>());

        return services;
    }
}
