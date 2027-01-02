using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Manages the pay a state counts differently.
/// </summary>
public interface IPayCodeStateRuleManager : ICatalogManager<PayCodeStateRule>
{
    /// <summary>
    /// Lists every record.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    Task<IReadOnlyList<PayCodeStateRule>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the rules for a pay code that are in effect on a day, without those the code has a treatment of its own for.
    /// </summary>
    /// <param name="code">The pay code.</param>
    /// <param name="day">The day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The rules, by state.</returns>
    Task<IReadOnlyList<PayCodeStateRule>> FindForAsync(PayCode code, DateOnly day, CancellationToken cancellationToken = default);
}
