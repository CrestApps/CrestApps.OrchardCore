using CrestApps.OrchardCore.FollowUps.Services;

namespace CrestApps.OrchardCore.Tests.Doubles;

/// <summary>
/// Keeps the notices of follow-ups instead of sending them, and refuses the recipients a test names.
/// </summary>
internal sealed class RecordingFollowUpNoticeSender : IFollowUpNoticeSender
{
    /// <summary>
    /// Gets the notices sent, in the order sent.
    /// </summary>
    public List<FollowUpNotice> Sent { get; } = [];

    /// <summary>
    /// Gets the ids of the recipients whose notice fails.
    /// </summary>
    public HashSet<string> Failing { get; } = [];

    /// <summary>
    /// Gets the ids of the recipients who can't be reached.
    /// </summary>
    public HashSet<string> Unreachable { get; } = [];

    public Task<bool> SendAsync(FollowUpNotice notice, CancellationToken cancellationToken = default)
    {
        var recipient = notice.FollowUp.Recipient.Id;

        if (Failing.Contains(recipient))
        {
            throw new InvalidOperationException("The notice could not be sent.");
        }

        if (Unreachable.Contains(recipient))
        {
            return Task.FromResult(false);
        }

        Sent.Add(notice);

        return Task.FromResult(true);
    }
}
