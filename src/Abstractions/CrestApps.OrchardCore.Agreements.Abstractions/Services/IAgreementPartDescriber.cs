using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Tells the agreement about the part a module keeps in its <c>Properties</c>. It says in words what an amendment changed, such as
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
    /// Brings the part in line with the rest of the agreement right before the agreement is saved, however it is saved. It
    /// refuses nothing: what makes an agreement wrong is said by an <see cref="IAgreementTermsValidator"/>. By default it
    /// changes nothing.
    /// </summary>
    /// <param name="agreement">The agreement as it is saved; it may not have the part.</param>
    /// <param name="stored">The agreement as it is stored, or <see langword="null"/> for a new one.</param>
    /// <param name="imported">The part as an import that changes the agreement brings it, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task SettleAsync(Agreement agreement, Agreement stored, JsonObject imported, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Describes what changed of the part. It is called only when something did.
    /// </summary>
    /// <param name="before">A copy of the agreement before the change; it may not have the part.</param>
    /// <param name="after">A copy of the agreement after it; it may not have the part.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The changes, each a text to show to the staff; none to say only that other terms changed.</returns>
    Task<IReadOnlyList<AgreementPartChange>> DescribeAsync(Agreement before, Agreement after, CancellationToken cancellationToken = default);

    /// <summary>
    /// Says what the part agrees to, for a document the customer signs, such as a proposal: "Maintenance: a visit every 6
    /// months". It is called only when the agreement has the part. Say every price and promise in it, and nothing that is
    /// meant for the staff. By default it says nothing.
    /// </summary>
    /// <param name="agreement">The agreement as it would be made.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The terms, a line each.</returns>
    Task<IReadOnlyList<string>> DescribeTermsAsync(Agreement agreement, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([]);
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
