using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// Schedules, pauses, resumes and cancels the follow-ups of records. Changes join the caller's unit of work: the
/// caller's session saves them with the change they belong to, or drops them with it.
/// </summary>
/// <remarks>
/// The queue changes follow-ups too, so a pause, resume or cancellation is kept as a request in the caller's session and
/// applied to the follow-up right after that session is saved. It can't make the caller's save fail, and the queue applies
/// it before it sends the next step. Until then the follow-up still reads as it was, also to its caller, so ask for one
/// change of a follow-up in a unit of work.
/// </remarks>
public interface IFollowUpService
{
    /// <summary>
    /// Schedules a follow-up of a record by a kind, with a step due at each offset of the kind's schedule (or of the
    /// request) after the anchor. An open follow-up of the same kind and record is canceled, so scheduling again starts
    /// the steps over; when two callers schedule at the same moment, the newer follow-up stays.
    /// </summary>
    /// <param name="request">What to follow up.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>
    /// The follow-up, or <see langword="null"/> when the kind is turned off or has no step.
    /// </returns>
    /// <exception cref="ArgumentException">The kind is not registered, or the request names no record, or a record or recipient that is too long.</exception>
    Task<FollowUp> ScheduleAsync(FollowUpRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels the open follow-ups of a record by a kind, such as when the proposal is signed.
    /// </summary>
    /// <param name="kind">The kind's name.</param>
    /// <param name="subject">The record.</param>
    /// <param name="reason">Why; optional.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many open follow-ups are being canceled.</returns>
    Task<int> CancelAsync(string kind, RecordRef subject, string reason = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels every open follow-up of a record, whatever its kind. Call it where the record is deleted; content items do so
    /// by themselves, and the queue checks the records of a kind with an <see cref="IRecordSource"/> before each step.
    /// </summary>
    /// <param name="subject">The record.</param>
    /// <param name="reason">Why; optional.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many open follow-ups are being canceled.</returns>
    Task<int> CancelAllAsync(RecordRef subject, string reason = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pauses the active follow-ups of a record by a kind, such as while a payment is processing.
    /// </summary>
    /// <param name="kind">The kind's name.</param>
    /// <param name="subject">The record.</param>
    /// <param name="reason">Why; optional.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many active follow-ups are being paused.</returns>
    Task<int> PauseAsync(string kind, RecordRef subject, string reason = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resumes the paused follow-ups of a record by a kind. The steps still to come move later by the time they were
    /// paused.
    /// </summary>
    /// <param name="kind">The kind's name.</param>
    /// <param name="subject">The record.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many paused follow-ups are being resumed.</returns>
    Task<int> ResumeAsync(string kind, RecordRef subject, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels a follow-up.
    /// </summary>
    /// <param name="followUp">The follow-up.</param>
    /// <param name="reason">Why; optional.</param>
    /// <param name="actor">The id of the user who cancels it, or <see langword="null"/> when code does.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when it is open, so that it is being canceled.</returns>
    Task<bool> CancelAsync(FollowUp followUp, string reason = null, string actor = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pauses a follow-up.
    /// </summary>
    /// <param name="followUp">The follow-up.</param>
    /// <param name="reason">Why; optional.</param>
    /// <param name="actor">The id of the user who pauses it, or <see langword="null"/> when code does.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when it is active, so that it is being paused.</returns>
    Task<bool> PauseAsync(FollowUp followUp, string reason = null, string actor = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resumes a paused follow-up. The steps still to come move later by the time it was paused.
    /// </summary>
    /// <param name="followUp">The follow-up.</param>
    /// <param name="actor">The id of the user who resumes it, or <see langword="null"/> when code does.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when it is paused, so that it is being resumed.</returns>
    Task<bool> ResumeAsync(FollowUp followUp, string actor = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a follow-up by id.
    /// </summary>
    /// <param name="followUpId">The id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The follow-up, or <see langword="null"/>.</returns>
    Task<FollowUp> FindByIdAsync(string followUpId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the follow-ups of a record, newest first.
    /// </summary>
    /// <param name="subject">The record.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The follow-ups.</returns>
    Task<IReadOnlyList<FollowUp>> ListBySubjectAsync(RecordRef subject, CancellationToken cancellationToken = default);
}
