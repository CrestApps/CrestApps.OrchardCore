using CrestApps.OrchardCore.Consent.Unsubscribe;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// The e-mail preferences page shows every list an address is on, with a switch, and the lists offered there to
/// everyone; turning a list back on goes through the list's own rules.
/// </summary>
public sealed class MailingListEmailPreferenceSourceTests
{
    [Fact]
    public async Task ListAsync_ShowsTheListsOfTheAddress_AndTheListsOfferedToEveryone()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var subscribed = harness.AddList(MailingListConfirmation.None);
        var left = harness.AddList(MailingListConfirmation.None);
        var offered = harness.AddList(MailingListConfirmation.Email);
        var notOffered = harness.AddList(MailingListConfirmation.Email);
        offered.ShowOnPreferencesPage = true;
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(subscribed), TestContext.Current.CancellationToken);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(left), TestContext.Current.CancellationToken);
        await harness.Service.UnsubscribeAsync(left.ItemId, "ada@example.com", MailingListMemberSources.UnsubscribeLink, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var choices = await Source(harness).ListAsync("ada@example.com", TestContext.Current.CancellationToken);

        // Assert
        Assert.True(choices.Single(choice => choice.Scope.Id == subscribed.ItemId).IsOn);
        Assert.False(choices.Single(choice => choice.Scope.Id == left.ItemId).IsOn);
        Assert.False(choices.Single(choice => choice.Scope.Id == offered.ItemId).IsOn);
        Assert.DoesNotContain(choices, choice => choice.Scope.Id == notOffered.ItemId);
    }

    [Fact]
    public async Task SetAsync_SwitchingAListOff_UnsubscribesOnlyThatList()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var first = harness.AddList(MailingListConfirmation.None);
        var second = harness.AddList(MailingListConfirmation.None);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(first), TestContext.Current.CancellationToken);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(second), TestContext.Current.CancellationToken);

        // Act
        var change = await Source(harness).SetAsync("ada@example.com", Scope(first), on: false, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(EmailPreferenceChange.Changed, change);
        Assert.Equal(MailingListMemberStatus.Unsubscribed, harness.Members.All.Single(member => member.ListId == first.ItemId).Status);
        Assert.Equal(MailingListMemberStatus.Subscribed, harness.Members.All.Single(member => member.ListId == second.ItemId).Status);
    }

    [Fact]
    public async Task SetAsync_SwitchingBackOnAListThePersonLeft_AsksThemToConfirmByEmail()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        await harness.Service.UnsubscribeAsync(list.ItemId, "ada@example.com", MailingListMemberSources.UnsubscribeLink, cancellationToken: TestContext.Current.CancellationToken);
        harness.Emails.Sent.Clear();

        // Act
        var change = await Source(harness).SetAsync("ada@example.com", Scope(list), on: true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(EmailPreferenceChange.ConfirmationSent, change);
        Assert.Equal(MailingListMemberStatus.Pending, Assert.Single(harness.Members.All).Status);
        Assert.Equal("confirm", Assert.Single(harness.Emails.Sent).Kind);
    }

    private static UnsubscribeScope Scope(MailingList list)
        => new() { Kind = MailingListsConstants.UnsubscribeScopeKind, Id = list.ItemId };

    private static MailingListEmailPreferenceSource Source(MailingListServiceHarness harness)
    {
        var services = new ServiceCollection()
            .AddSingleton<IMailingListMemberService>(harness.Service)
            .BuildServiceProvider();

        return new MailingListEmailPreferenceSource(harness.Lists.Object, harness.Members, services);
    }
}
