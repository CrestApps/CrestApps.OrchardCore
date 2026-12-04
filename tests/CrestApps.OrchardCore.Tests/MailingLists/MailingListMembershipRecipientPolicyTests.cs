using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Outreach.Models;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// A run to a mailing list skips a recipient who is no longer subscribed to it: who left the list after the run read
/// its page, or while their e-mail waited for the sending address to have room.
/// </summary>
public sealed class MailingListMembershipRecipientPolicyTests
{
    private readonly InMemoryMailingListMemberStore _members = new();

    [Theory]
    [InlineData(MailingListMemberStatus.Subscribed, null)]
    [InlineData(MailingListMemberStatus.Unsubscribed, MailingListMembershipRecipientPolicy.NotSubscribed)]
    [InlineData(MailingListMemberStatus.Cleaned, MailingListMembershipRecipientPolicy.NotSubscribed)]
    public async Task ARecipientOfAListRun_IsSkippedOnceNoLongerSubscribed(MailingListMemberStatus status, string expected)
    {
        // Arrange
        await _members.CreateAsync(new MailingListMember { ItemId = "m1", ListId = "list-1", NormalizedEmail = "ada@example.com", Status = status }, TestContext.Current.CancellationToken);
        var policy = new MailingListMembershipRecipientPolicy(_members);

        // Act
        var reason = await policy.GetSkipReasonAsync(ListRun("list-1"), new OutreachRecipient { Address = "Ada@Example.com" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, reason);
    }

    [Fact]
    public async Task AnAddressThatLeftTheListEntirely_IsSkipped()
    {
        // Arrange
        var policy = new MailingListMembershipRecipientPolicy(_members);

        // Act
        var reason = await policy.GetSkipReasonAsync(ListRun("list-1"), new OutreachRecipient { Address = "gone@example.com" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListMembershipRecipientPolicy.NotSubscribed, reason);
    }

    [Fact]
    public async Task ARunToAnotherAudience_IsLeftAlone()
    {
        // Arrange
        var policy = new MailingListMembershipRecipientPolicy(_members);
        var run = new OutreachRun { AudienceSource = "MarketingSegment" };

        // Act
        var reason = await policy.GetSkipReasonAsync(run, new OutreachRecipient { Address = "ada@example.com" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(reason);
    }

    private static OutreachRun ListRun(string listId)
    {
        var run = new OutreachRun { AudienceSource = MailingListsConstants.OutreachAudienceSource };
        run.Properties[MailingListsConstants.OutreachListIdProperty] = listId;

        return run;
    }
}
