using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// A record a section of an accepted estimate can be turned into, besides an invoice, such as an agreement made from the
/// estimate's recurring services section. Invoicing runs a target once per estimate and section
/// (<see cref="IEstimateCommandService.ConvertSectionAsync"/>) and records what it made on the estimate. Modules
/// register theirs with <c>AddEstimateConversionTarget</c>.
/// </summary>
public interface IEstimateConversionTarget
{
    /// <summary>
    /// Gets the target's name, such as <c>Agreement</c>, kept on the section heading that names it.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets whether staff choose the target for a section. A target another module runs by itself, such as the agreement a
    /// signed proposal becomes, isn't offered.
    /// </summary>
    bool CanBeChosen
        => true;

    /// <summary>
    /// Tells whether a section of an estimate can be turned into the target.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="section">The section; read <see cref="EstimateSection.IncludedLines"/>, which leaves out the optional
    /// lines not chosen.</param>
    /// <returns>Whether it can.</returns>
    bool CanConvert(Estimate estimate, EstimateSection section);

    /// <summary>
    /// Turns a section of an estimate into the target, in the unit of work of the conversion. It saves nothing when it
    /// returns <see langword="null"/>.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="section">The section; read <see cref="EstimateSection.IncludedLines"/>, which leaves out the optional
    /// lines not chosen.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The record made, as <c>Kind:Id</c>, or <see langword="null"/> when nothing was made.</returns>
    Task<string> ConvertAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken = default);

    /// <summary>
    /// Says why the target makes nothing of a section, in words for the estimate's page and history: why
    /// <see cref="CanConvert"/> refuses it, or why the last <see cref="ConvertAsync"/> made nothing. The default says
    /// nothing, and Invoicing shows its general message.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="section">The section.</param>
    /// <returns>Why, or <see langword="null"/>.</returns>
    string ExplainRefusal(Estimate estimate, EstimateSection section)
        => null;
}

/// <summary>
/// Decides how billable work is grouped into invoices, such as one invoice per project. Modules register theirs with
/// <c>AddInvoiceGroupingPolicy</c>; billing reads the one whose name the settings choose.
/// </summary>
public interface IInvoiceGroupingPolicy
{
    /// <summary>
    /// Gets the policy's name, such as <c>PerProject</c>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gives the key billable items with the same value are invoiced together under.
    /// </summary>
    /// <param name="item">The billable item.</param>
    /// <returns>The key; <see langword="null"/> leaves the item to the default grouping (by party and currency).</returns>
    string GroupKeyOf(BillableItem item);
}

/// <summary>
/// Registers estimate conversion targets and invoice grouping policies.
/// </summary>
public static class InvoicingExtensionPointExtensions
{
    /// <summary>
    /// Adds an estimate conversion target.
    /// </summary>
    /// <typeparam name="TTarget">The target.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddEstimateConversionTarget<TTarget>(this IServiceCollection services)
        where TTarget : class, IEstimateConversionTarget
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IEstimateConversionTarget, TTarget>());

        return services;
    }

    /// <summary>
    /// Adds an invoice grouping policy.
    /// </summary>
    /// <typeparam name="TPolicy">The policy.</typeparam>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddInvoiceGroupingPolicy<TPolicy>(this IServiceCollection services)
        where TPolicy : class, IInvoiceGroupingPolicy
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IInvoiceGroupingPolicy, TPolicy>());

        return services;
    }
}
