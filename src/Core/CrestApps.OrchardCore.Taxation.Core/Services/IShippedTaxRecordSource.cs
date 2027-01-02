using CrestApps.OrchardCore.Taxation.Core.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// A list of records that ships with a module as recipes, compared with the site's on Payroll tax updates. Register one
/// with <see cref="ShippedTaxRecordsServiceCollectionExtensions.AddShippedTaxRecords"/>.
/// </summary>
public interface IShippedTaxRecordSource
{
    /// <summary>
    /// Gets the name it is chosen by in an address.
    /// </summary>
    string Id { get; }

    /// <summary>
    /// Gets what the list is called.
    /// </summary>
    LocalizedString Name { get; }

    /// <summary>
    /// Gets the permission its own page needs.
    /// </summary>
    Permission Permission { get; }

    /// <summary>
    /// Compares what ships with the site's records.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The comparison.</returns>
    Task<ShippedIncomeTaxRules> CompareAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds what the site doesn't have, and replaces of the rest only what is named.
    /// </summary>
    /// <param name="set">The comparison.</param>
    /// <param name="replace">The ids of the records whose shipped values replace the site's.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was refused, in words.</returns>
    Task<IReadOnlyList<string>> AddAsync(ShippedIncomeTaxRules set, ICollection<string> replace, CancellationToken cancellationToken = default);
}
