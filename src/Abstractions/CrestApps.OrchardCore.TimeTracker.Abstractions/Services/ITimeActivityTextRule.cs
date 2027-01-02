using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Says whether an AI model may read what a person wrote on a record, when a day's time is suggested from their work.
/// The module that owns the record registers it, such as Tickets for a desk without an AI assistant. The work itself
/// still counts; only its title is left out when a rule refuses it.
/// </summary>
public interface ITimeActivityTextRule
{
    /// <summary>
    /// Returns whether a model may read what was written on a record.
    /// </summary>
    /// <param name="subject">The record.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when it may, or when the record isn't the rule's.</returns>
    Task<bool> MayReadAsync(RecordRef subject, CancellationToken cancellationToken = default);
}
