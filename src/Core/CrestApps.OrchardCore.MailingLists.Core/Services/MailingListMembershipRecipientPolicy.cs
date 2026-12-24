using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.MailingLists.Core.Services;

/// <summary>
/// Skips a recipient of a run to a mailing list who is no longer subscribed to it: who unsubscribed from the list after
/// the run read its page, or before an e-mail the sending address held back went out.
/// </summary>
public sealed class MailingListMembershipRecipientPolicy : IOutreachRecipientPolicy
{
    /// <summary>
    /// The reason a recipient who left the list is skipped.
    /// </summary>
    public const string NotSubscribed = "NotSubscribed";

    private readonly IMailingListMemberStore _members;

    /// <summary>
    /// Initializes a new instance of the <see cref="MailingListMembershipRecipientPolicy"/> class.
    /// </summary>
    /// <param name="members">The member store.</param>
    public MailingListMembershipRecipientPolicy(IMailingListMemberStore members)
    {
        _members = members;
    }

    /// <inheritdoc/>
    public async Task<string> GetSkipReasonAsync(OutreachRun run, OutreachRecipient recipient, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(recipient);

        if (!string.Equals(run.AudienceSource, MailingListsConstants.OutreachAudienceSource, StringComparison.Ordinal)
            || MailingListAudienceSource.ListIdOf(run) is not { Length: > 0 } listId
            || EmailAddresses.Normalize(recipient.Address) is not { } address)
        {
            return null;
        }

        var member = await _members.FindAsync(listId, address, cancellationToken);

        return member?.Status == MailingListMemberStatus.Subscribed
            ? null
            : NotSubscribed;
    }
}
