using CrestApps.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

/// <summary>
/// Manages the occupations whose tips qualify.
/// </summary>
public interface ITippedOccupationManager : ICatalogManager<TippedOccupation>
{
    /// <summary>
    /// Lists every record.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records.</returns>
    Task<IReadOnlyList<TippedOccupation>> ListAsync(CancellationToken cancellationToken = default);
}
