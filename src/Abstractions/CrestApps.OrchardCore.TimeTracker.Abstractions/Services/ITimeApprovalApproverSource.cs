using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Names more people who may approve a time approval, beyond the person's manager, such as the project manager of a
/// project task in the period (registered by Projects). Each person named decides every stage of the request.
/// </summary>
public interface ITimeApprovalApproverSource
{
    /// <summary>
    /// Finds the people who may approve the period.
    /// </summary>
    /// <param name="approval">The approval being submitted.</param>
    /// <param name="entries">The period's time.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Their user ids.</returns>
    Task<IReadOnlyList<string>> GetApproverUserIdsAsync(TimeApproval approval, IReadOnlyList<TimeEntry> entries, CancellationToken cancellationToken = default);
}
