using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Invitations;

/// <summary>
/// Emails an invitation, and keeps on the person that they got one.
/// </summary>
internal sealed class MoodleInvitationSender : IOutreachChannelSender
{
    private readonly MoodleInvitationPeople _people;
    private readonly ITemplatedEmailSender _emails;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleInvitationSender"/> class.
    /// </summary>
    /// <param name="people">The people.</param>
    /// <param name="emails">Sends the email.</param>
    /// <param name="clock">The clock.</param>
    public MoodleInvitationSender(MoodleInvitationPeople people, ITemplatedEmailSender emails, IClock clock)
    {
        _people = people;
        _emails = emails;
        _clock = clock;
    }

    /// <inheritdoc/>
    public string Name
        => MoodleInvitationConstants.Name;

    /// <inheritdoc/>
    public bool ObservesQuietHours(OutreachRun run)
        => false;

    /// <inheritdoc/>
    public async Task<OutreachSendResult> SendAsync(OutreachRun run, OutreachRecipient recipient, OutreachContent content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(content);

        // Without an email service nothing is wrong with the person: the batch is tried again later.
        if (!_emails.CanSend)
        {
            throw new InvalidOperationException("The site can't send email.");
        }

        if (await _people.FindAsync(recipient.Key, cancellationToken) is not { } user)
        {
            return OutreachSendResult.Failure("The user is gone.");
        }

        var before = MoodleInvitationMark.Find(user);

        if (before?.RunId == run.ItemId)
        {
            return OutreachSendResult.Success();
        }

        // The mark is saved before the email goes, so a stop between the two never sends it a second time.
        await _people.MarkAsync(user, new MoodleInvitationMark { RunId = run.ItemId, SentUtc = _clock.UtcNow }, cancellationToken);

        var isSent = await _emails.SendAsync(
            new TemplatedEmail { To = recipient.Address, Reference = recipient.Key },
            _ => Task.FromResult(new TemplatedEmailContent { Subject = content.Subject, Text = content.TextBody, Html = content.Body }),
            cancellationToken);

        if (isSent)
        {
            return OutreachSendResult.Success();
        }

        if (await _people.FindAsync(recipient.Key, cancellationToken) is { } refused)
        {
            await _people.MarkAsync(refused, before, cancellationToken);
        }

        return OutreachSendResult.Failure("The email was not accepted.");
    }
}
