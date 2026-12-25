using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates.Models;

namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// Manages work roles. Saving runs the work role handlers, which keep codes unique.
/// </summary>
public interface IWorkRoleManager : ICatalogManager<WorkRole>
{
    /// <summary>
    /// Finds the work role with a code, whatever its case.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The role, or <see langword="null"/>.</returns>
    Task<WorkRole> FindByCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets what uses a work role (<see cref="IRateUsage"/>).
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What uses the role, empty when nothing does.</returns>
    Task<IReadOnlyList<string>> GetUsagesAsync(WorkRole role, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a work role unless something uses it (<see cref="IRateUsage"/>).
    /// </summary>
    /// <param name="role">The role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What uses the role, empty when it was deleted.</returns>
    Task<IReadOnlyList<string>> TryDeleteAsync(WorkRole role, CancellationToken cancellationToken = default);
}
