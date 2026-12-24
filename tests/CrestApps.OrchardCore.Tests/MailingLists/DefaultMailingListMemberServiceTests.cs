using CrestApps.Core.Security;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// Sign-up, verification and unsubscribe through the member service: each confirmation mode, the two consent checks,
/// the same answer for an address already on the list, the verification link (expired, rotated, second click), an old
/// link after an unsubscribe, the provider's changes (silent for addresses that never signed up on the site, a push when
/// an observer asks for one) and retrying a failed sync.
/// </summary>
public sealed class DefaultMailingListMemberServiceTests
{
    [Fact]
    public async Task SubscribeAsync_ADoubleOptInList_KeepsTheMemberPending_AndSendsTheConfirmLink()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);

        // Act
        var result = await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.ConfirmationSent, result.Outcome);
        var member = Assert.Single(harness.Members.All);
        Assert.Equal(MailingListMemberStatus.Pending, member.Status);
        Assert.Equal("ada@example.com", member.NormalizedEmail);
        Assert.Equal("Send me the news.", member.Consent.Text);
        Assert.Equal("203.0.113.5", member.Consent.SignUpAddress.Value);
        Assert.Equal(harness.Clock.UtcNow, member.Consent.ConfirmationSentUtc);
        var sent = Assert.Single(harness.Emails.Sent);
        Assert.Equal("confirm", sent.Kind);
        Assert.False(string.IsNullOrEmpty(sent.Nonce));
    }

    [Fact]
    public async Task SubscribeAsync_KeepsOnlyAHashOfTheAddress_WhenTheSettingsSaySo_AndTheHashMatchesTheAddress()
    {
        // Arrange
        var harness = new MailingListServiceHarness(RemoteAddressStorageMode.Hashed);
        var list = harness.AddList(MailingListConfirmation.Email);
        list.ConsentTextVersion = 3;
        var request = new MailingListSubscribeRequest
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Source = MailingListMemberSources.Widget,
            ClientAddress = "::ffff:203.0.113.5",
            UserAgent = "Mozilla/5.0 (test)",
        };

        // Act
        await harness.Service.SubscribeAsync(request, TestContext.Current.CancellationToken);

        // Assert: no address in clear, but the hash confirms the IPv4 address the request came from.
        var evidence = Assert.Single(harness.Members.All).Consent;
        Assert.Equal(RemoteAddressStorageMode.Hashed, evidence.SignUpAddress.Mode);
        Assert.DoesNotContain("203.0.113.5", evidence.SignUpAddress.Value, StringComparison.Ordinal);
        Assert.True(harness.ConsentAddresses.Matches(evidence.SignUpAddress, "203.0.113.5"));
        Assert.False(harness.ConsentAddresses.Matches(evidence.SignUpAddress, "203.0.113.6"));
        Assert.Null(harness.ConsentAddresses.Reveal(evidence.SignUpAddress));
        Assert.Equal("Mozilla/5.0 (test)", evidence.SignUpUserAgent);
        Assert.Equal(3, evidence.TextVersion);
        Assert.Null(evidence.ClientAddress);
    }

    [Fact]
    public async Task VerifyAsync_KeepsTheConfirmingClicksTimeAddressAndBrowser()
    {
        // Arrange
        var harness = new MailingListServiceHarness(RemoteAddressStorageMode.Encrypted);
        var list = harness.AddList(MailingListConfirmation.Email);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        var member = Assert.Single(harness.Members.All);
        var token = harness.LinkFor(member, list);
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(10);

        // Act
        var result = await harness.Service.VerifyAsync(token, new MailingListClientInfo { Address = "198.51.100.7", UserAgent = "Phone mail app" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListVerifyOutcome.Verified, result.Outcome);
        var evidence = member.Consent;
        Assert.Equal(harness.Clock.UtcNow, evidence.ConfirmedUtc);
        Assert.Equal(RemoteAddressStorageMode.Encrypted, evidence.ConfirmedAddress.Mode);
        Assert.NotEqual("198.51.100.7", evidence.ConfirmedAddress.Value);
        Assert.Equal("198.51.100.7", harness.ConsentAddresses.Reveal(evidence.ConfirmedAddress));
        Assert.Equal("Phone mail app", evidence.ConfirmedUserAgent);
        Assert.Equal("203.0.113.5", harness.ConsentAddresses.Reveal(evidence.SignUpAddress));
    }

    [Fact]
    public async Task SubscribeAsync_AnAdminAddition_KeepsTheAdminWithTheEvidence_AndAsTheAuthorOfTheChange()
    {
        // Arrange
        var recorder = new ContextRecordingObserver();
        var harness = new MailingListServiceHarness(recorder);
        var list = harness.AddList(MailingListConfirmation.Email);
        var request = new MailingListSubscribeRequest
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Source = MailingListMemberSources.Admin,
            AddedByUserId = "admin-1",
            ConsentForm = "Signed up on paper at the trade fair",
            Silent = true,
            Status = MailingListMemberStatus.Subscribed,
        };

        // Act
        await harness.Service.SubscribeAsync(request, TestContext.Current.CancellationToken);

        // Assert
        var evidence = Assert.Single(harness.Members.All).Consent;
        Assert.Equal("admin-1", evidence.AddedByUserId);
        Assert.Equal("Signed up on paper at the trade fair", evidence.Form);
        Assert.All(recorder.Contexts, context => Assert.Equal("admin-1", context.ActorUserId));
        Assert.NotEmpty(recorder.Contexts);
    }

    [Fact]
    public async Task SubscribeAsync_ASingleOptInList_SubscribesAtOnce_AndSendsTheWelcome()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);

        // Act
        var result = await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Subscribed, result.Outcome);
        Assert.Equal(MailingListMemberStatus.Subscribed, Assert.Single(harness.Members.All).Status);
        Assert.Equal("welcome", Assert.Single(harness.Emails.Sent).Kind);
        Assert.Empty(harness.Recorded);
    }

    [Fact]
    public async Task SubscribeAsync_ASingleOptInListAndAMarketingOptOutOnFile_SendsAConfirmationAnyway()
    {
        // Arrange
        var harness = new MailingListServiceHarness { MarketingOptOut = true };
        var list = harness.AddList(MailingListConfirmation.None);

        // Act
        var result = await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.ConfirmationSent, result.Outcome);
        Assert.Equal(MailingListMemberStatus.Pending, Assert.Single(harness.Members.All).Status);
        Assert.Equal("confirm", Assert.Single(harness.Emails.Sent).Kind);
    }

    [Fact]
    public async Task SubscribeAsync_AnAddressThatMayNotBeEmailed_IsRefused_WithoutAnEmail()
    {
        // Arrange
        var harness = new MailingListServiceHarness { DoNotEmail = true };
        var list = harness.AddList(MailingListConfirmation.Email);

        // Act
        var result = await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Refused, result.Outcome);
        Assert.Empty(harness.Members.All);
        Assert.Empty(harness.Emails.Sent);
    }

    [Fact]
    public async Task SubscribeAsync_AnAddressAlreadySubscribed_ChangesNothing_AndSendsNothing()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        harness.Emails.Sent.Clear();

        // Act
        var result = await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list, "ADA@example.com "), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.AlreadySubscribed, result.Outcome);
        Assert.True(result.Succeeded);
        Assert.Single(harness.Members.All);
        Assert.Empty(harness.Emails.Sent);
    }

    [Fact]
    public async Task SubscribeAsync_ASignedInUserWithTheConfirmedAccountEmail_IsSubscribedAndVerified_AndOptsIn()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);
        var request = new MailingListSubscribeRequest
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Source = MailingListMemberSources.Widget,
            UserId = "user1",
            EmailVerifiedByAccount = true,
        };

        // Act
        var result = await harness.Service.SubscribeAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Subscribed, result.Outcome);
        var member = Assert.Single(harness.Members.All);
        Assert.NotNull(member.EmailVerifiedUtc);
        var optIn = Assert.Single(harness.Recorded);
        Assert.False(optIn.OptedOut);
        Assert.Equal(ConsentPurposes.Marketing, optIn.Purpose);
        Assert.Equal(MailingListsConstants.ConsentSourceName, optIn.Source);
    }

    [Fact]
    public async Task SubscribeAsync_AnAdminAddition_IsSilent_AndSubscribes()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);
        var request = new MailingListSubscribeRequest
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Source = MailingListMemberSources.Admin,
            Silent = true,
            Status = MailingListMemberStatus.Subscribed,
        };

        // Act
        var result = await harness.Service.SubscribeAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Subscribed, result.Outcome);
        Assert.Empty(harness.Emails.Sent);
    }

    [Fact]
    public async Task SubscribeAsync_AnAdminAdditionOfAnAddressThatUnsubscribed_IsRefused_AndChangesNothing()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        await harness.Service.UnsubscribeAsync(list.ItemId, "ada@example.com", MailingListMemberSources.UnsubscribeLink, cancellationToken: TestContext.Current.CancellationToken);
        harness.Sync.Invocations.Clear();

        // Act
        var result = await harness.Service.SubscribeAsync(AdminAddition(list), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Refused, result.Outcome);
        Assert.Equal(MailingListMemberStatus.Unsubscribed, Assert.Single(harness.Members.All).Status);
        harness.Sync.Verify(queue => queue.QueueAsync(It.IsAny<MailingList>(), It.IsAny<MailingListMember>(), It.IsAny<MailingListPushKind>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task SubscribeAsync_AnAdminAdditionWhileANewSignUpAfterLeavingWaits_IsRefused_AndThePersonCanStillConfirm()
    {
        // Arrange: the person left, then the address was signed up again and waits for its confirmation.
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        await harness.Service.UnsubscribeAsync(list.ItemId, "ada@example.com", MailingListMemberSources.UnsubscribeLink, cancellationToken: TestContext.Current.CancellationToken);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        var token = harness.LinkFor(Assert.Single(harness.Members.All), list);

        // Act
        var added = await harness.Service.SubscribeAsync(AdminAddition(list), TestContext.Current.CancellationToken);
        var confirmed = await harness.Service.VerifyAsync(token, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Refused, added.Outcome);
        Assert.Equal(MailingListVerifyOutcome.Verified, confirmed.Outcome);
        Assert.Equal(MailingListMemberStatus.Subscribed, Assert.Single(harness.Members.All).Status);
    }

    [Fact]
    public async Task SubscribeAsync_AnAdminAdditionOfAPendingAddressThatNeverLeft_Subscribes()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);

        // Act
        var result = await harness.Service.SubscribeAsync(AdminAddition(list), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Subscribed, result.Outcome);
        Assert.Equal(MailingListMemberStatus.Subscribed, Assert.Single(harness.Members.All).Status);
    }

    [Fact]
    public async Task SubscribeAsync_ASingleOptInListAndAnAddressThatUnsubscribed_SendsAConfirmation_AndOnlyTheLinkSubscribes()
    {
        // Arrange: the person left a list without confirmation.
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        await harness.Service.UnsubscribeAsync(list.ItemId, "ada@example.com", MailingListMemberSources.UnsubscribeLink, cancellationToken: TestContext.Current.CancellationToken);
        harness.Emails.Sent.Clear();

        // Act: anyone types the address into the form again.
        var result = await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.ConfirmationSent, result.Outcome);
        var member = Assert.Single(harness.Members.All);
        Assert.Equal(MailingListMemberStatus.Pending, member.Status);
        Assert.Equal("confirm", Assert.Single(harness.Emails.Sent).Kind);

        var confirmed = await harness.Service.VerifyAsync(harness.LinkFor(member, list), TestContext.Current.CancellationToken);

        Assert.Equal(MailingListVerifyOutcome.Verified, confirmed.Outcome);
        Assert.Equal(MailingListMemberStatus.Subscribed, member.Status);
    }

    [Fact]
    public async Task SubscribeAsync_AnAddressThatUnsubscribedAndTheSignedInPersonsAccountProves_SubscribesAtOnce()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        await harness.Service.UnsubscribeAsync(list.ItemId, "ada@example.com", MailingListMemberSources.UnsubscribeLink, cancellationToken: TestContext.Current.CancellationToken);
        var request = new MailingListSubscribeRequest
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Source = MailingListMemberSources.Widget,
            UserId = "user1",
            EmailVerifiedByAccount = true,
        };

        // Act
        var result = await harness.Service.SubscribeAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Subscribed, result.Outcome);
        Assert.Equal(MailingListMemberStatus.Subscribed, Assert.Single(harness.Members.All).Status);
    }

    [Fact]
    public async Task SubscribeAsync_KeepsWhereTheMemberFirstSignedUp_WhenTheySignUpAgainElsewhere()
    {
        // Arrange: the first sign-up named no place, the second one the footer.
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        await harness.Service.SubscribeAsync(SignUpAt(list, "  footer  "), TestContext.Current.CancellationToken);

        // Act
        await harness.Service.SubscribeAsync(SignUpAt(list, "blog"), TestContext.Current.CancellationToken);

        // Assert: the first place given stays, trimmed, while the system source follows the latest sign-up.
        var member = Assert.Single(harness.Members.All);
        Assert.Equal("footer", member.SourceName);
        Assert.Equal(MailingListMemberSources.Widget, member.Source);
    }

    [Fact]
    public async Task SubscribeAsync_CutsALongSignUpPlace_ToWhatTheListFiltersOn()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);

        // Act
        await harness.Service.SubscribeAsync(SignUpAt(list, new string('x', 100)), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(64, Assert.Single(harness.Members.All).SourceName.Length);
    }

    [Fact]
    public async Task SubscribeAsync_MoreConfirmationsThanTheCap_IsRefused()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);

        for (var i = 0; i < 3; i++)
        {
            await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        }

        // Act
        var result = await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list, "ada+other@example.com"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Refused, result.Outcome);
        Assert.Equal(3, harness.Emails.Sent.Count);
    }

    [Fact]
    public async Task VerifyAsync_TheConfirmLink_SubscribesThePendingMember_AndASecondClickChangesNothing()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        var token = harness.LinkFor(Assert.Single(harness.Members.All), list);

        // Act
        var read = await harness.Service.ReadVerificationAsync(token, TestContext.Current.CancellationToken);
        var first = await harness.Service.VerifyAsync(token, TestContext.Current.CancellationToken);
        var second = await harness.Service.VerifyAsync(token, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListVerifyOutcome.Ready, read.Outcome);
        Assert.Equal(MailingListVerifyOutcome.Verified, first.Outcome);
        Assert.Equal(MailingListVerifyOutcome.AlreadyVerified, second.Outcome);
        var member = Assert.Single(harness.Members.All);
        Assert.Equal(MailingListMemberStatus.Subscribed, member.Status);
        Assert.NotNull(member.EmailVerifiedUtc);
        Assert.Single(harness.Recorded);
        Assert.Equal(new[] { "confirm", "welcome" }, harness.Emails.Sent.Select(email => email.Kind));
    }

    [Fact]
    public async Task VerifyAsync_ALinkPastItsEnd_IsExpired_AndCanAskForANewOne()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        var token = harness.LinkFor(Assert.Single(harness.Members.All), list);
        harness.Clock.Advance(list.ConfirmationLinkLifetime + TimeSpan.FromHours(1));

        // Act
        var result = await harness.Service.VerifyAsync(token, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListVerifyOutcome.Expired, result.Outcome);
        Assert.NotNull(result.Member);
        Assert.Equal(MailingListMemberStatus.Pending, Assert.Single(harness.Members.All).Status);
    }

    [Fact]
    public async Task VerifyAsync_AnOlderLinkAfterANewOneWasSent_IsExpired()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        var member = Assert.Single(harness.Members.All);
        var oldToken = harness.LinkFor(member, list);

        // Act
        var resent = await harness.Service.ResendConfirmationAsync(member.ItemId, TestContext.Current.CancellationToken);
        var result = await harness.Service.VerifyAsync(oldToken, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(resent);
        Assert.Equal(MailingListVerifyOutcome.Expired, result.Outcome);
        Assert.NotEqual(harness.Emails.Sent[0].Nonce, harness.Emails.Sent[1].Nonce);
    }

    [Fact]
    public async Task SubscribeAsync_KeepsTheTagsItWasGiven_AndAddsNewOnesOnceEach()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);
        var first = MailingListServiceHarness.SignUp(list);
        var again = MailingListServiceHarness.SignUp(list);

        // Act
        await harness.Service.SubscribeAsync(new MailingListSubscribeRequest { ListId = first.ListId, Email = first.Email, Source = first.Source, Tags = ["trade-fair", " "] }, TestContext.Current.CancellationToken);
        await harness.Service.SubscribeAsync(new MailingListSubscribeRequest { ListId = again.ListId, Email = again.Email, Source = again.Source, Tags = ["Trade-Fair", "vip"] }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["trade-fair", "vip"], Assert.Single(harness.Members.All).Tags);
    }

    [Fact]
    public async Task CleanAsync_MarksTheAddressCleanedOnEveryList_IncludingASignUpWaitingForItsConfirmation()
    {
        // Arrange: subscribed on one list, waiting for its confirmation on another, and left a third.
        var harness = new MailingListServiceHarness();
        var subscribed = harness.AddList(MailingListConfirmation.None);
        var pending = harness.AddList(MailingListConfirmation.Email);
        var left = harness.AddList(MailingListConfirmation.None);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(subscribed), TestContext.Current.CancellationToken);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(pending), TestContext.Current.CancellationToken);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(left), TestContext.Current.CancellationToken);
        await harness.Service.UnsubscribeAsync(left.ItemId, "ada@example.com", MailingListMemberSources.UnsubscribeLink, cancellationToken: TestContext.Current.CancellationToken);
        harness.Sync.Invocations.Clear();

        // Act
        var changed = await harness.Service.CleanAsync("Ada@Example.com", MailingListMemberSources.Bounce, "HardBounce", TestContext.Current.CancellationToken);

        // Assert: both active memberships are cleaned, the one that left stays as it is, and the provider of each cleaned
        // membership is told to stop mailing the address (an unsubscribe), since the bounce came from the site's sending.
        Assert.Equal(2, changed);
        Assert.Equal(MailingListMemberStatus.Cleaned, harness.Members.All.Single(member => member.ListId == subscribed.ItemId).Status);
        Assert.Equal(MailingListMemberStatus.Cleaned, harness.Members.All.Single(member => member.ListId == pending.ItemId).Status);
        Assert.Equal("HardBounce", harness.Members.All.Single(member => member.ListId == pending.ItemId).UnsubscribeReason);
        Assert.Equal(MailingListMemberStatus.Unsubscribed, harness.Members.All.Single(member => member.ListId == left.ItemId).Status);
        harness.Sync.Verify(queue => queue.QueueAsync(It.IsAny<MailingList>(), It.Is<MailingListMember>(member => member.Status == MailingListMemberStatus.Cleaned), MailingListPushKind.Unsubscribe, It.IsAny<CancellationToken>()), Times.Exactly(2));
        harness.Sync.Verify(queue => queue.QueueAsync(It.IsAny<MailingList>(), It.IsAny<MailingListMember>(), It.IsNotIn(MailingListPushKind.Unsubscribe), It.IsAny<CancellationToken>()), Times.Never());
    }

    [Fact]
    public async Task CleanAsync_AnAddressOnNoList_ChangesNothing()
    {
        var harness = new MailingListServiceHarness();
        harness.AddList(MailingListConfirmation.None);

        Assert.Equal(0, await harness.Service.CleanAsync("nobody@example.com", MailingListMemberSources.Bounce, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task UnsubscribeAsync_EndsTheMembership_AndAnOldLinkNeverBringsItBack()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Email);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        var token = harness.LinkFor(Assert.Single(harness.Members.All), list);

        // Act
        var changed = await harness.Service.UnsubscribeAsync(list.ItemId, "ADA@example.com", MailingListMemberSources.UnsubscribeLink, cancellationToken: TestContext.Current.CancellationToken);
        var result = await harness.Service.VerifyAsync(token, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, changed);
        Assert.Equal(MailingListVerifyOutcome.Expired, result.Outcome);
        var member = Assert.Single(harness.Members.All);
        Assert.Equal(MailingListMemberStatus.Unsubscribed, member.Status);
        Assert.Null(member.VerificationNonce);
    }

    [Fact]
    public async Task SubscribeAsync_AnObserverThatWaitsForVerification_GetsAClaimLinkSentInsteadOfTheWelcome()
    {
        // Arrange
        var harness = new MailingListServiceHarness(new RequestsVerificationObserver());
        var list = harness.AddList(MailingListConfirmation.None);

        // Act
        var result = await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Subscribed, result.Outcome);
        var sent = Assert.Single(harness.Emails.Sent);
        Assert.Equal("claim", sent.Kind);
        Assert.False(string.IsNullOrEmpty(sent.Nonce));
    }

    [Fact]
    public async Task SubscribeAsync_WhatAnObserverAdds_GoesInTheWelcome_ButShowsOnlyOnceVerified()
    {
        // Arrange
        var harness = new MailingListServiceHarness(new AddingObserver());
        var list = harness.AddList(MailingListConfirmation.None, sendWelcome: false);

        // Act
        var result = await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailingListSubscribeOutcome.Subscribed, result.Outcome);
        Assert.Null(result.Additions);
        var sent = Assert.Single(harness.Emails.Sent);
        Assert.Equal("welcome", sent.Kind);
        Assert.Equal("WELCOME-1", sent.Additions?.Values["Code"]);
        Assert.Equal("WELCOME-1", Assert.Single(sent.Additions.Blocks).Highlight);
    }

    [Fact]
    public async Task ApplyProviderChangeAsync_AnOlderChangeThanTheLastStatusChange_IsIgnored()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);
        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        await harness.Service.UnsubscribeAsync(list.ItemId, "ada@example.com", MailingListMemberSources.UnsubscribeLink, cancellationToken: TestContext.Current.CancellationToken);
        var late = new MailingListProviderChange
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Status = MailingListMemberStatus.Subscribed,
            OccurredUtc = harness.Clock.UtcNow.AddMinutes(-5),
        };

        // Act
        var applied = await harness.Service.ApplyProviderChangeAsync(late, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(applied);
        Assert.Equal(MailingListMemberStatus.Unsubscribed, Assert.Single(harness.Members.All).Status);
    }

    [Fact]
    public async Task ApplyProviderChangeAsync_AnAddressTheSiteNeverHad_IsSilent_AndGetsNoEmail()
    {
        // Arrange
        var observer = new RecordingObserver();
        var harness = new MailingListServiceHarness(observer);
        var list = harness.AddList(MailingListConfirmation.Provider);

        // Act
        var applied = await harness.Service.ApplyProviderChangeAsync(ProviderConfirmation(list, harness), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(applied);
        var member = Assert.Single(harness.Members.All);
        Assert.Equal(MailingListMemberSources.Provider, member.Source);
        Assert.Equal(MailingListMemberStatus.Subscribed, member.Status);
        Assert.NotEmpty(observer.Contexts);
        Assert.All(observer.Contexts, context => Assert.True(context.Silent));
        Assert.Empty(harness.Emails.Sent);
    }

    [Fact]
    public async Task ApplyProviderChangeAsync_AProviderMemberConfirmedLater_StaysSilent()
    {
        // Arrange
        var observer = new RecordingObserver();
        var harness = new MailingListServiceHarness(observer);
        var list = harness.AddList(MailingListConfirmation.Provider);
        var pending = new MailingListProviderChange
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Status = MailingListMemberStatus.Pending,
            OccurredUtc = harness.Clock.UtcNow,
        };

        await harness.Service.ApplyProviderChangeAsync(pending, TestContext.Current.CancellationToken);
        harness.Clock.Advance(TimeSpan.FromMinutes(5));
        observer.Contexts.Clear();

        // Act
        var applied = await harness.Service.ApplyProviderChangeAsync(ProviderConfirmation(list, harness), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(applied);
        Assert.NotNull(Assert.Single(harness.Members.All).EmailVerifiedUtc);
        Assert.Contains(observer.Contexts, context => context.Event == nameof(IMailingListMemberObserver.VerifiedAsync));
        Assert.All(observer.Contexts, context => Assert.True(context.Silent));
    }

    [Fact]
    public async Task ApplyProviderChangeAsync_ASiteSignUpConfirmedByTheProvider_IsNotSilent()
    {
        // Arrange
        var observer = new RecordingObserver();
        var harness = new MailingListServiceHarness(observer);
        var list = harness.AddList(MailingListConfirmation.Provider);

        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        harness.Clock.Advance(TimeSpan.FromMinutes(5));
        observer.Contexts.Clear();

        // Act
        var applied = await harness.Service.ApplyProviderChangeAsync(ProviderConfirmation(list, harness), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(applied);
        var verified = Assert.Single(observer.Contexts, context => context.Event == nameof(IMailingListMemberObserver.VerifiedAsync));
        Assert.False(verified.Silent);
    }

    [Fact]
    public async Task ApplyProviderChangeAsync_AnAddressChange_LocksTheNewAddressToo()
    {
        // Arrange: a member whose address the provider reports changed.
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);

        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list, "old@example.com"), TestContext.Current.CancellationToken);
        harness.Clock.Advance(TimeSpan.FromMinutes(5));
        harness.Locks.Taken.Clear();

        var change = new MailingListProviderChange
        {
            ListId = list.ItemId,
            Email = "old@example.com",
            NewEmail = "New@Example.com",
            OccurredUtc = harness.Clock.UtcNow,
        };

        // Act
        var applied = await harness.Service.ApplyProviderChangeAsync(change, TestContext.Current.CancellationToken);

        // Assert: a sign-up of the new address holds that address's lock, so the change waits for it rather than both
        // writing the address.
        Assert.True(applied);
        Assert.Equal("new@example.com", Assert.Single(harness.Members.All).NormalizedEmail);
        Assert.Contains(MailingListMemberChanges.LockKey(list.ItemId, "old@example.com"), harness.Locks.Taken.Keys);
        Assert.Contains(MailingListMemberChanges.LockKey(list.ItemId, "new@example.com"), harness.Locks.Taken.Keys);
    }

    [Fact]
    public async Task ApplyProviderChangeAsync_AProviderSubscribe_NeverRecordsAMarketingOptIn()
    {
        // Arrange: the person stopped all marketing; then the provider reports them subscribed and confirmed, as an
        // admin's add or an import there does.
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Provider);

        // Act
        var applied = await harness.Service.ApplyProviderChangeAsync(ProviderConfirmation(list, harness), TestContext.Current.CancellationToken);

        // Assert: the member follows the provider, but the person's own opt-out is left as it is.
        Assert.True(applied);
        Assert.Equal(MailingListMemberStatus.Subscribed, Assert.Single(harness.Members.All).Status);
        Assert.DoesNotContain(harness.Recorded, change => !change.OptedOut);
    }

    [Fact]
    public async Task ApplyProviderChangeAsync_AnObserverThatAsksForAPush_QueuesAnUpsertForTheProvider()
    {
        // Arrange
        var harness = new MailingListServiceHarness(new RequestsProviderPushObserver());
        var list = harness.AddList(MailingListConfirmation.Provider);

        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        harness.Clock.Advance(TimeSpan.FromMinutes(5));
        harness.Sync.Invocations.Clear();

        // Act
        await harness.Service.ApplyProviderChangeAsync(ProviderConfirmation(list, harness), TestContext.Current.CancellationToken);

        // Assert
        var member = Assert.Single(harness.Members.All);
        harness.Sync.Verify(queue => queue.QueueAsync(list, member, MailingListPushKind.Upsert, It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task ApplyProviderChangeAsync_WithoutAPushRequest_PushesNothingBack()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.Provider);

        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);
        harness.Clock.Advance(TimeSpan.FromMinutes(5));
        harness.Sync.Invocations.Clear();

        // Act
        await harness.Service.ApplyProviderChangeAsync(ProviderConfirmation(list, harness), TestContext.Current.CancellationToken);

        // Assert
        harness.Sync.Verify(queue => queue.QueueAsync(It.IsAny<MailingList>(), It.IsAny<MailingListMember>(), It.IsAny<MailingListPushKind>(), It.IsAny<CancellationToken>()), Times.Never());
        Assert.Equal(MailingListSyncState.Synced, Assert.Single(harness.Members.All).SyncState);
    }

    [Theory]
    [InlineData(MailingListMemberStatus.Subscribed, MailingListPushKind.Upsert)]
    [InlineData(MailingListMemberStatus.Pending, MailingListPushKind.Upsert)]
    [InlineData(MailingListMemberStatus.Unsubscribed, MailingListPushKind.Unsubscribe)]
    public async Task RetrySyncAsync_AMemberWhoseLastChangeFailed_QueuesItsStateAgain(MailingListMemberStatus status, MailingListPushKind expected)
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);

        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);

        var member = Assert.Single(harness.Members.All);

        member.Status = status;
        member.SyncState = MailingListSyncState.Failed;
        member.SyncError = "Mailchimp refused the change.";
        harness.Sync.Invocations.Clear();

        // Act
        var retried = await harness.Service.RetrySyncAsync(member.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(retried);
        harness.Sync.Verify(queue => queue.QueueAsync(list, member, expected, It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task RetrySyncAsync_AMemberWhoseLastChangeDidNotFail_ChangesNothing()
    {
        // Arrange
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);

        await harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list), TestContext.Current.CancellationToken);

        var member = Assert.Single(harness.Members.All);

        harness.Sync.Invocations.Clear();

        // Act
        var retried = await harness.Service.RetrySyncAsync(member.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(retried);
        harness.Sync.Verify(queue => queue.QueueAsync(It.IsAny<MailingList>(), It.IsAny<MailingListMember>(), It.IsAny<MailingListPushKind>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    private static MailingListProviderChange ProviderConfirmation(MailingList list, MailingListServiceHarness harness)
        => new()
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Status = MailingListMemberStatus.Subscribed,
            Verified = true,
            OccurredUtc = harness.Clock.UtcNow,
        };

    [Fact]
    public async Task VerifyAsync_AnImportedMemberWhoConfirmsLater_StaysSilent()
    {
        // Arrange: imported as waiting for its confirmation, then sent the link with Resend Confirmation.
        var observer = new RecordingObserver();
        var harness = new MailingListServiceHarness(observer);
        var list = harness.AddList(MailingListConfirmation.Email);

        await harness.Service.SubscribeAsync(new MailingListSubscribeRequest
        {
            ListId = list.ItemId,
            Email = "imported@example.com",
            Source = MailingListMemberSources.Import,
            Silent = true,
            Status = MailingListMemberStatus.Pending,
        }, TestContext.Current.CancellationToken);

        Assert.True(await harness.Service.ResendConfirmationAsync(Assert.Single(harness.Members.All).ItemId, TestContext.Current.CancellationToken));
        observer.Contexts.Clear();

        // Act
        var result = await harness.Service.VerifyAsync(harness.LinkFor(Assert.Single(harness.Members.All), list), TestContext.Current.CancellationToken);

        // Assert: what reads Silent, such as the welcome offer, never treats a member the site added as a sign-up.
        Assert.Equal(MailingListVerifyOutcome.Verified, result.Outcome);
        Assert.Contains(observer.Contexts, context => context.Event == nameof(IMailingListMemberObserver.VerifiedAsync));
        Assert.All(observer.Contexts, context => Assert.True(context.Silent));
    }

    [Fact]
    public async Task SubscribeAsync_KeepsALimitedConsentForm()
    {
        // Arrange: the form comes from the sign-up's return URL, which a visitor chooses.
        var harness = new MailingListServiceHarness();
        var list = harness.AddList(MailingListConfirmation.None);
        var signUp = MailingListServiceHarness.SignUp(list);

        // Act
        await harness.Service.SubscribeAsync(new MailingListSubscribeRequest { ListId = signUp.ListId, Email = signUp.Email, Source = signUp.Source, ConsentForm = "/" + new string('a', 5_000) }, TestContext.Current.CancellationToken);

        // Assert
        Assert.InRange(Assert.Single(harness.Members.All).Consent.Form.Length, 1, 500);
    }

    private sealed class RecordingObserver : IMailingListMemberObserver
    {
        public List<(string Event, bool Silent)> Contexts { get; } = [];

        public Task SignedUpAsync(MailingListMemberContext context)
            => Record(nameof(SignedUpAsync), context);

        public Task SubscribedAsync(MailingListMemberContext context)
            => Record(nameof(SubscribedAsync), context);

        public Task VerifiedAsync(MailingListMemberContext context)
            => Record(nameof(VerifiedAsync), context);

        public Task UnsubscribedAsync(MailingListMemberContext context)
            => Record(nameof(UnsubscribedAsync), context);

        public Task ErasedAsync(MailingListMemberContext context)
            => Record(nameof(ErasedAsync), context);

        private Task Record(string eventName, MailingListMemberContext context)
        {
            Contexts.Add((eventName, context.Silent));

            return Task.CompletedTask;
        }
    }

    // What the admin's Add Member asks for.
    private static MailingListSubscribeRequest SignUpAt(MailingList list, string sourceName)
        => new()
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Source = MailingListMemberSources.Widget,
            SourceId = "widget1",
            SourceName = sourceName,
        };

    private static MailingListSubscribeRequest AdminAddition(MailingList list)
        => new()
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Source = MailingListMemberSources.Admin,
            Silent = true,
            Status = MailingListMemberStatus.Subscribed,
        };

    private sealed class RequestsProviderPushObserver : MailingListMemberObserverBase
    {
        public override Task VerifiedAsync(MailingListMemberContext context)
        {
            context.RequestsProviderPush = true;

            return Task.CompletedTask;
        }
    }

    private sealed class AddingObserver : MailingListMemberObserverBase
    {
        public override Task SignedUpAsync(MailingListMemberContext context)
        {
            context.Additions.Values["Code"] = "WELCOME-1";
            context.Additions.Blocks.Add(new MailingListContentBlock { Title = "A gift", Highlight = "WELCOME-1" });

            return Task.CompletedTask;
        }
    }

    private sealed class RequestsVerificationObserver : MailingListMemberObserverBase
    {
        public override Task SignedUpAsync(MailingListMemberContext context)
        {
            context.RequestsVerification = true;

            return Task.CompletedTask;
        }
    }

    private sealed class ContextRecordingObserver : MailingListMemberObserverBase
    {
        public List<MailingListMemberContext> Contexts { get; } = [];

        public override Task SignedUpAsync(MailingListMemberContext context)
        {
            Contexts.Add(context);

            return Task.CompletedTask;
        }

        public override Task SubscribedAsync(MailingListMemberContext context)
        {
            Contexts.Add(context);

            return Task.CompletedTask;
        }
    }
}
