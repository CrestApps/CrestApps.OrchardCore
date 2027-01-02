using CrestApps.OrchardCore.TimeTracker.Models;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Says which days a person's approval period covers, such as their Payroll pay schedule's pay period. The time approval
/// service asks every provider and takes the first answer; without one, the period is the week from Monday to Sunday in
/// the person's time zone.
/// </summary>
public interface ITimeApprovalPeriodProvider
{
    /// <summary>
    /// Gets the order the provider is asked in; lower first: a person's own period, such as their pay schedule's, comes
    /// before a site's default.
    /// </summary>
    int Order { get; }

    /// <summary>
    /// Finds the period a day of a person's time belongs to.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="staffMemberId">The person's staff record, or <see langword="null"/>.</param>
    /// <param name="date">The day, in the person's time zone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The period, or <see langword="null"/> when this provider doesn't know it.</returns>
    Task<TimeApprovalWindow> GetPeriodAsync(string userId, string staffMemberId, DateOnly date, CancellationToken cancellationToken = default);
}
