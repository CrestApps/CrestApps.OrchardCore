using CrestApps.Core.AI.Tooling;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Provides the AI tool instances the current user is allowed to assign to a model.
/// </summary>
public interface IAIToolInstanceAccessor
{
    /// <summary>
    /// Gets the stored tool instances the current user is authorized to use.
    /// Returns an empty collection when the tool instances feature is disabled or when there is no current user.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The accessible tool instances.</returns>
    Task<IList<AIToolInstance>> GetAccessibleInstancesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets every stored tool instance, whether the current user may use it or not, such as to tell a deleted instance from one
    /// the user may not pick. Returns an empty collection when the tool instances feature is disabled.
    /// </summary>
    /// <param name="cancellationToken">The token used to cancel the operation.</param>
    /// <returns>The stored tool instances.</returns>
    Task<IList<AIToolInstance>> GetAllInstancesAsync(CancellationToken cancellationToken = default);
}
