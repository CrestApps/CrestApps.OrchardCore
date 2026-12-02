using CrestApps.OrchardCore.MailingLists.Core.Emails;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// Records the mailing lists e-mails instead of sending them, with the nonce each link e-mail was made with.
/// </summary>
internal sealed class RecordingMailingListEmails : IMailingListEmails
{
    public List<(string Kind, string MemberId, string Nonce, MailingListIncentive Incentive)> Sent { get; } = [];

    public Task<bool> SendConfirmAsync(MailingList list, MailingListMember member, MailingListIncentive incentive, CancellationToken cancellationToken = default)
        => Record("confirm", member, incentive);

    public Task<bool> SendWelcomeAsync(MailingList list, MailingListMember member, MailingListIncentive incentive, CancellationToken cancellationToken = default)
        => Record("welcome", member, incentive);

    public Task<bool> SendClaimAsync(MailingList list, MailingListMember member, CancellationToken cancellationToken = default)
        => Record("claim", member, incentive: null);

    public Task<int> ForgetAsync(MailingListMember member, CancellationToken cancellationToken = default)
        => Task.FromResult(0);

    private Task<bool> Record(string kind, MailingListMember member, MailingListIncentive incentive)
    {
        Sent.Add((kind, member.ItemId, member.VerificationNonce, incentive));

        return Task.FromResult(true);
    }
}
