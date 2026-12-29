using System.Security.Claims;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Says whether a person may log time on a record, as the record's own page decides it. Ask every rule before logging
/// someone's time on a record from anywhere else, such as an accepted time suggestion. The module that keeps the records
/// registers one with <c>services.AddTimeEntryRecordAccess&lt;T&gt;()</c>.
/// </summary>
public interface ITimeEntryRecordAccess
{
    /// <summary>
    /// Finds why a person may not log time on a record now.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="record">The record the time is for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why, for that person, or <see langword="null"/> when they may, or the record is not this rule's.</returns>
    Task<string> FindRefusalAsync(ClaimsPrincipal user, RecordRef record, CancellationToken cancellationToken = default);
}
