using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Services;

/// <summary>
/// Manages how each state's local tax codes are found.
/// </summary>
public interface ILocalTaxCodeRuleManager : ICatalogManager<LocalTaxCodeRule>
{
    /// <summary>
    /// Lists every record.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    Task<IReadOnlyList<LocalTaxCodeRule>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the rules in effect on a day, by state.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The rules.</returns>
    Task<IReadOnlyList<LocalTaxCodeRule>> FindForAsync(DateOnly day, CancellationToken cancellationToken = default);
}
