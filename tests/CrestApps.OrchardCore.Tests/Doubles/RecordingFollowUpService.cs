using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// Follow-ups kept in memory, for tests of modules that schedule and cancel them. A change is applied at once, not after
/// the caller's save.
/// </summary>
internal sealed class RecordingFollowUpService : IFollowUpService
{
    /// <summary>
    /// Gets every follow-up scheduled, in the order scheduled.
    /// </summary>
    public List<FollowUp> FollowUps { get; } = [];

    /// <summary>
    /// Gets the follow-ups whose steps may still be sent.
    /// </summary>
    public IReadOnlyList<FollowUp> Open
        => [.. FollowUps.Where(followUp => followUp.IsOpen)];

    public async Task<FollowUp> ScheduleAsync(FollowUpRequest request, CancellationToken cancellationToken = default)
    {
        await CancelAsync(request.Kind, request.Subject, "Scheduled again.", cancellationToken);

        var followUp = new FollowUp
        {
            ItemId = $"follow-up-{FollowUps.Count + 1}",
            Kind = request.Kind,
            Subject = request.Subject,
            Recipient = request.Recipient,
            AnchorUtc = request.AnchorUtc,
            State = FollowUpState.Active,
            Sequence = FollowUps.Count + 1,
        };

        foreach (var (key, value) in request.Data ?? new Dictionary<string, string>())
        {
            followUp.Data[key] = value;
        }

        FollowUps.Add(followUp);

        return followUp;
    }

    public Task<int> CancelAsync(string kind, RecordRef subject, string reason = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(followUp => followUp.Kind == kind && followUp.Subject == subject, FollowUpState.Canceled, reason));

    public Task<int> CancelAllAsync(RecordRef subject, string reason = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(followUp => followUp.Subject == subject, FollowUpState.Canceled, reason));

    public Task<int> PauseAsync(string kind, RecordRef subject, string reason = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(followUp => followUp.Kind == kind && followUp.Subject == subject, FollowUpState.Paused, reason));

    public Task<int> ResumeAsync(string kind, RecordRef subject, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(followUp => followUp.Kind == kind && followUp.Subject == subject, FollowUpState.Active, null));

    public Task<bool> CancelAsync(FollowUp followUp, string reason = null, string actor = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(item => item.ItemId == followUp.ItemId, FollowUpState.Canceled, reason, actor) > 0);

    public Task<bool> PauseAsync(FollowUp followUp, string reason = null, string actor = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(item => item.ItemId == followUp.ItemId, FollowUpState.Paused, reason, actor) > 0);

    public Task<bool> ResumeAsync(FollowUp followUp, string actor = null, CancellationToken cancellationToken = default)
        => Task.FromResult(Change(item => item.ItemId == followUp.ItemId, FollowUpState.Active, null, actor) > 0);

    public Task<FollowUp> FindByIdAsync(string followUpId, CancellationToken cancellationToken = default)
        => Task.FromResult(FollowUps.Find(followUp => followUp.ItemId == followUpId));

    public Task<IReadOnlyList<FollowUp>> ListBySubjectAsync(RecordRef subject, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<FollowUp>>([.. FollowUps.Where(followUp => followUp.Subject == subject).OrderByDescending(followUp => followUp.Sequence)]);

    private int Change(Func<FollowUp, bool> matches, FollowUpState state, string reason, string actor = null)
    {
        var changed = FollowUps.Where(followUp => followUp.IsOpen && matches(followUp)).ToList();

        foreach (var followUp in changed)
        {
            followUp.State = state;
            followUp.StateReason = reason;
            followUp.StateChangedBy = actor;
        }

        return changed.Count;
    }
}
