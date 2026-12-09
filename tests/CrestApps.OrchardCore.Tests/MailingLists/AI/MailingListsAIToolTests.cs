using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.AI;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Models;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using PassThroughLocalizer = CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<CrestApps.OrchardCore.MailingLists.MailingListsAIToolsStartup>;
using QueryContext = CrestApps.Core.Models.QueryContext;

namespace CrestApps.OrchardCore.Tests.MailingLists.AI;

/// <summary>
/// The mailing list tools act as the signed-in caller with the permission of the page they mirror, change members only
/// through the member service (so consent, the provider outbox and the evidence stay right), never show the network
/// address, browser, verification value or profile field values of a member, and register with the approvals their
/// rows ask for. The <c>mailingList</c> kind is written through the list's editor and never projects its properties.
/// </summary>
public sealed class MailingListsAIToolTests
{
    private const string Mailchimp = "Mailchimp";

    private readonly MailingListServiceHarness _harness = new();
    private readonly Mock<IMailingListProviderResolver> _providers = new();

    public MailingListsAIToolTests()
    {
        _providers.Setup(resolver => resolver.Find(It.IsAny<string>())).Returns((string name) => Provider(name));
    }

    public static TheoryData<string, string> ToolPermissions => new()
    {
        { ListMailingListsTool.TheName, MailingListsPermissions.ViewMailingListMembers.Name },
        { ListMailingListMembersTool.TheName, MailingListsPermissions.ViewMailingListMembers.Name },
        { GetMailingListMemberTool.TheName, MailingListsPermissions.ViewMailingListMembers.Name },
        { GetMailingListSyncStatusTool.TheName, MailingListsPermissions.ViewMailingListMembers.Name },
        { AddMailingListMemberTool.TheName, MailingListsPermissions.ManageMailingListMembers.Name },
        { UnsubscribeMailingListMembersTool.TheName, MailingListsPermissions.ManageMailingListMembers.Name },
        { ResendMailingListConfirmationTool.TheName, MailingListsPermissions.ManageMailingListMembers.Name },
        { RetryMailingListSyncTool.TheName, MailingListsPermissions.ManageMailingListMembers.Name },
        { EraseMailingListAddressTool.TheName, MailingListsPermissions.ManageMailingListMembers.Name },
    };

    [Theory]
    [MemberData(nameof(ToolPermissions))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName, string permission)
    {
        // Arrange
        Assert.NotNull(permission);
        var (list, _) = await SubscribedAsync();

        // Act
        var result = await InvokeAsync(toolName, Build(signedIn: false), Arguments(toolName, list));

        // Assert
        Assert.Equal(MailingListsAIToolBase.NotAllowedMessage, result);
        Assert.All(_harness.Members.All, member => Assert.Equal(MailingListMemberStatus.Subscribed, member.Status));
    }

    [Theory]
    [MemberData(nameof(ToolPermissions))]
    public async Task Tool_RefusesACallerWithoutThePermissionOfItsPage(string toolName, string permission)
    {
        // Arrange
        var (list, _) = await SubscribedAsync();
        var services = Build(authorize: (asked, _) => asked.Name != permission);

        // Act
        var result = await InvokeAsync(toolName, services, Arguments(toolName, list));

        // Assert
        Assert.Equal(MailingListsAIToolBase.NotAllowedMessage, result);
        Assert.Equal(permission, Assert.Single(services.GetRequiredService<FakeAuthorizationService>().Checks).Permission);
        Assert.Single(_harness.Members.All);
        Assert.All(_harness.Members.All, member => Assert.Equal(MailingListMemberStatus.Subscribed, member.Status));
    }

    [Fact]
    public async Task Tool_RefusesAnArgumentItDoesNotDeclare()
    {
        // Act
        var result = await InvokeAsync(EraseMailingListAddressTool.TheName, Build(), new() { ["address"] = "ada@example.com" });

        // Assert
        Assert.StartsWith("Nothing was done: 'address' is not an argument", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListMailingLists_GivesEachListItsSettingsAndTheCountsByState()
    {
        // Arrange
        var news = _harness.AddList(MailingListConfirmation.None);
        var offers = _harness.AddList(MailingListConfirmation.Email);
        offers.ProviderName = Mailchimp;
        await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(news, "ada@example.com"), TestContext.Current.CancellationToken);
        await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(news, "bob@example.com"), TestContext.Current.CancellationToken);
        await _harness.Service.UnsubscribeAsync(news.ItemId, "bob@example.com", MailingListMemberSources.Admin, cancellationToken: TestContext.Current.CancellationToken);
        var ann = (await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(offers, "ann@example.com"), TestContext.Current.CancellationToken)).Member;

        // The provider outbox (a double here) marks a member of a list kept at a provider as waiting for it.
        ann.SyncState = MailingListSyncState.Pending;
        _harness.Lists.Setup(manager => manager.PageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<QueryContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PageResult<MailingList> { Count = 2, Entries = [news, offers] });

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListMailingListsTool.TheName, Build(), []));

        // Assert
        var items = json.GetProperty("items").EnumerateArray().ToArray();
        var first = items.Single(item => item.GetProperty("id").GetString() == news.ItemId);
        var second = items.Single(item => item.GetProperty("id").GetString() == offers.ItemId);

        Assert.Equal(2, json.GetProperty("total").GetInt32());
        Assert.Equal(1, first.GetProperty("members").GetProperty("subscribed").GetInt32());
        Assert.Equal(1, first.GetProperty("members").GetProperty("unsubscribed").GetInt32());
        Assert.Equal(0, first.GetProperty("members").GetProperty("pending").GetInt32());
        Assert.True(first.GetProperty("keptOnTheSite").GetBoolean());
        Assert.Equal("Send me the news.", first.GetProperty("consentText").GetString());
        Assert.Equal(1, second.GetProperty("members").GetProperty("pending").GetInt32());
        Assert.Equal(1, second.GetProperty("members").GetProperty("notSynced").GetInt32());
        Assert.Equal(Mailchimp, second.GetProperty("provider").GetString());
        Assert.Equal("email", second.GetProperty("confirmation").GetString());
    }

    [Fact]
    public async Task ListMailingListMembers_AppliesTheStatusFilter_AndFindsEveryListOfAnAddress()
    {
        // Arrange
        var news = _harness.AddList(MailingListConfirmation.None);
        var offers = _harness.AddList(MailingListConfirmation.None);
        await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(news, "ada@example.com"), TestContext.Current.CancellationToken);
        await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(news, "bob@example.com"), TestContext.Current.CancellationToken);
        await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(offers, "ada@example.com"), TestContext.Current.CancellationToken);
        await _harness.Service.UnsubscribeAsync(news.ItemId, "bob@example.com", MailingListMemberSources.Admin, cancellationToken: TestContext.Current.CancellationToken);
        var services = Build();

        // Act
        var left = AgentToolTestContext.ReadJson(await InvokeAsync(ListMailingListMembersTool.TheName, services, new() { ["listId"] = news.ItemId, ["status"] = "unsubscribed" }));
        var ada = AgentToolTestContext.ReadJson(await InvokeAsync(ListMailingListMembersTool.TheName, services, new() { ["email"] = "Ada@Example.com" }));
        var badStatus = await InvokeAsync(ListMailingListMembersTool.TheName, services, new() { ["listId"] = news.ItemId, ["status"] = "gone" });

        // Assert
        var member = Assert.Single(left.GetProperty("items").EnumerateArray());

        Assert.Equal("bob@example.com", member.GetProperty("email").GetString());
        Assert.Equal("unsubscribed", member.GetProperty("status").GetString());
        Assert.Equal(1, left.GetProperty("total").GetInt32());
        Assert.Equal(2, ada.GetProperty("total").GetInt32());
        Assert.Equal([news.ItemId, offers.ItemId], ada.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("listId").GetString()).Order(StringComparer.Ordinal));
        Assert.StartsWith("Nothing was found: status must be", badStatus, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetMailingListMember_GivesTheEvidenceOfConsent_ButNeverTheNetworkAddressBrowserNonceOrFieldValues()
    {
        // Arrange
        var list = _harness.AddList(MailingListConfirmation.Email);
        var signUp = new MailingListSubscribeRequest
        {
            ListId = list.ItemId,
            Email = "ada@example.com",
            Source = MailingListMemberSources.Widget,
            SourceId = "widget1",
            ConsentForm = "/blog/welcome",
            ClientAddress = "203.0.113.5",
            UserAgent = "SecretBrowser/9.1",
        };

        var member = (await _harness.Service.SubscribeAsync(signUp, TestContext.Current.CancellationToken)).Member;
        member.Fields["WelcomeCode"] = "WELCOME-7Q2X";

        // Act
        var result = await InvokeAsync(GetMailingListMemberTool.TheName, Build(), new() { ["memberId"] = member.ItemId });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("pending", json.GetProperty("status").GetString());
        Assert.Equal("Send me the news.", json.GetProperty("consent").GetProperty("text").GetString());
        Assert.Equal("/blog/welcome", json.GetProperty("consent").GetProperty("whereAgreed").GetString());
        Assert.Equal("Welcome code", Assert.Single(json.GetProperty("profileFields").EnumerateArray()).GetString());
        Assert.False(string.IsNullOrEmpty(member.VerificationNonce));
        Assert.DoesNotContain("203.0.113", result, StringComparison.Ordinal);
        Assert.DoesNotContain("SecretBrowser", result, StringComparison.Ordinal);
        Assert.DoesNotContain("WELCOME-7Q2X", result, StringComparison.Ordinal);
        Assert.DoesNotContain(member.VerificationNonce, result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMailingListMember_RefusesWithoutTheCallersWordOrWhereThePersonAgreed()
    {
        // Arrange
        var list = _harness.AddList(MailingListConfirmation.Email);
        var services = Build();

        // Act
        var noConsent = await InvokeAsync(AddMailingListMemberTool.TheName, services, new() { ["listId"] = list.ItemId, ["email"] = "ada@example.com", ["whereAgreed"] = "Trade fair", ["holdsConsent"] = false });
        var noPlace = await InvokeAsync(AddMailingListMemberTool.TheName, services, new() { ["listId"] = list.ItemId, ["email"] = "ada@example.com", ["whereAgreed"] = " ", ["holdsConsent"] = true });
        var badEmail = await InvokeAsync(AddMailingListMemberTool.TheName, services, new() { ["listId"] = list.ItemId, ["email"] = "ada", ["whereAgreed"] = "Trade fair", ["holdsConsent"] = true });

        // Assert
        Assert.StartsWith("Nothing was added: a person is added by hand only when the user says they hold", noConsent, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was added: say where and how", noPlace, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was added: give one valid e-mail address", badEmail, StringComparison.Ordinal);
        Assert.Empty(_harness.Members.All);
    }

    [Fact]
    public async Task AddMailingListMember_SubscribesAtOnceWithoutAnEmail_AndKeepsTheCallerAndThePlaceAsEvidence()
    {
        // Arrange: the list confirms sign-ups by e-mail, but a person added by hand is subscribed at once.
        var list = _harness.AddList(MailingListConfirmation.Email);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(AddMailingListMemberTool.TheName, Build(), new()
        {
            ["listId"] = list.ItemId,
            ["email"] = "Ada@Example.com",
            ["name"] = "Ada Lovelace",
            ["whereAgreed"] = "Signed up on paper at the trade fair",
            ["holdsConsent"] = true,
        }));

        // Assert
        var member = Assert.Single(_harness.Members.All);

        Assert.True(json.GetProperty("added").GetBoolean());
        Assert.Equal(member.ItemId, json.GetProperty("memberId").GetString());
        Assert.Equal(MailingListMemberStatus.Subscribed, member.Status);
        Assert.Equal(MailingListMemberSources.Admin, member.Source);
        Assert.Equal(AgentToolTestContext.UserId, member.Consent.AddedByUserId);
        Assert.Equal("Signed up on paper at the trade fair", member.Consent.Form);
        Assert.Equal("Ada Lovelace", member.Contact.Name);
        Assert.Empty(_harness.Emails.Sent);
    }

    [Fact]
    public async Task AddMailingListMember_RefusesAnAddressThatLeftTheList()
    {
        // Arrange
        var (list, _) = await SubscribedAsync();
        await _harness.Service.UnsubscribeAsync(list.ItemId, "ada@example.com", MailingListMemberSources.UnsubscribeLink, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var result = await InvokeAsync(AddMailingListMemberTool.TheName, Build(), new() { ["listId"] = list.ItemId, ["email"] = "ada@example.com", ["whereAgreed"] = "Phone call", ["holdsConsent"] = true });

        // Assert
        Assert.Equal("Nothing was added: The address left the list. Only a new sign-up can bring it back.", result);
        Assert.Equal(MailingListMemberStatus.Unsubscribed, Assert.Single(_harness.Members.All).Status);
    }

    [Fact]
    public async Task UnsubscribeMailingListMembers_UnsubscribesChosenMembers_AndAnAddressFromEveryList()
    {
        // Arrange
        var news = _harness.AddList(MailingListConfirmation.None);
        var offers = _harness.AddList(MailingListConfirmation.None);
        var ada = (await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(news, "ada@example.com"), TestContext.Current.CancellationToken)).Member;
        var bob = (await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(offers, "bob@example.com"), TestContext.Current.CancellationToken)).Member;
        await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(news, "cy@example.com"), TestContext.Current.CancellationToken);
        await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(offers, "cy@example.com"), TestContext.Current.CancellationToken);
        var services = Build();

        // Act: bob is on another list than the one named, so only ada leaves; then cy leaves every list.
        var chosen = AgentToolTestContext.ReadJson(await InvokeAsync(UnsubscribeMailingListMembersTool.TheName, services, new()
        {
            ["memberIds"] = new[] { ada.ItemId, bob.ItemId },
            ["listId"] = news.ItemId,
            ["reason"] = "Asked by phone",
        }));
        var everyList = AgentToolTestContext.ReadJson(await InvokeAsync(UnsubscribeMailingListMembersTool.TheName, services, new() { ["email"] = "cy@example.com" }));

        // Assert
        Assert.Equal(1, chosen.GetProperty("unsubscribed").GetInt32());
        Assert.Equal(MailingListMemberStatus.Unsubscribed, ada.Status);
        Assert.Equal("Asked by phone", ada.UnsubscribeReason);
        Assert.Equal(MailingListMemberStatus.Subscribed, bob.Status);
        Assert.Equal(2, everyList.GetProperty("unsubscribed").GetInt32());
        Assert.All(_harness.Members.All.Where(member => member.NormalizedEmail == "cy@example.com"), member => Assert.Equal(MailingListMemberStatus.Unsubscribed, member.Status));
    }

    [Fact]
    public async Task ResendMailingListConfirmation_SendsToPendingMembers_SkipsOthers_AndReportsTheThrottle()
    {
        // Arrange: the sign-up sent the first link; the throttle allows three in fifteen minutes.
        var confirmed = _harness.AddList(MailingListConfirmation.None);
        var list = _harness.AddList(MailingListConfirmation.Email);
        var pending = (await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list, "ada@example.com"), TestContext.Current.CancellationToken)).Member;
        var subscribed = (await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(confirmed, "bob@example.com"), TestContext.Current.CancellationToken)).Member;
        subscribed.EmailVerifiedUtc = _harness.Clock.UtcNow;
        var services = Build();

        // Act
        var first = AgentToolTestContext.ReadJson(await InvokeAsync(ResendMailingListConfirmationTool.TheName, services, new() { ["memberIds"] = new[] { pending.ItemId, subscribed.ItemId } }));
        await InvokeAsync(ResendMailingListConfirmationTool.TheName, services, new() { ["memberIds"] = new[] { pending.ItemId } });
        var throttled = AgentToolTestContext.ReadJson(await InvokeAsync(ResendMailingListConfirmationTool.TheName, services, new() { ["memberIds"] = new[] { pending.ItemId } }));

        // Assert
        Assert.Equal(1, first.GetProperty("sent").GetInt32());
        Assert.Equal(1, first.GetProperty("skipped").GetInt32());
        Assert.Equal(0, throttled.GetProperty("sent").GetInt32());
        Assert.Equal(1, throttled.GetProperty("heldBack").GetInt32());
        Assert.Equal(3, _harness.Emails.Sent.Count(sent => sent.MemberId == pending.ItemId));
        Assert.DoesNotContain(_harness.Emails.Sent, sent => sent.MemberId == subscribed.ItemId && sent.Kind != "welcome");
    }

    [Fact]
    public async Task RetryMailingListSync_QueuesFailedMembersAgain_AndRefusesAListKeptOnTheSite()
    {
        // Arrange
        var local = _harness.AddList(MailingListConfirmation.None);
        var list = _harness.AddList(MailingListConfirmation.None);
        list.ProviderName = Mailchimp;
        var failed = (await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list, "ada@example.com"), TestContext.Current.CancellationToken)).Member;
        var synced = (await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list, "bob@example.com"), TestContext.Current.CancellationToken)).Member;
        failed.SyncState = MailingListSyncState.Failed;
        synced.SyncState = MailingListSyncState.Synced;
        _harness.Sync.Invocations.Clear();
        var services = Build();

        // Act
        var byList = AgentToolTestContext.ReadJson(await InvokeAsync(RetryMailingListSyncTool.TheName, services, new() { ["listId"] = list.ItemId }));
        var onTheSite = await InvokeAsync(RetryMailingListSyncTool.TheName, services, new() { ["listId"] = local.ItemId });

        // Assert
        Assert.Equal(1, byList.GetProperty("queued").GetInt32());
        _harness.Sync.Verify(queue => queue.QueueAsync(It.Is<MailingList>(value => value.ItemId == list.ItemId), It.Is<MailingListMember>(value => value.ItemId == failed.ItemId), MailingListPushKind.Upsert, It.IsAny<CancellationToken>()), Times.Once());
        _harness.Sync.Verify(queue => queue.QueueAsync(It.IsAny<MailingList>(), It.Is<MailingListMember>(value => value.ItemId == synced.ItemId), It.IsAny<MailingListPushKind>(), It.IsAny<CancellationToken>()), Times.Never());
        Assert.StartsWith("Nothing was queued:", onTheSite, StringComparison.Ordinal);
        Assert.Contains("kept on the site", onTheSite, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EraseMailingListAddress_ErasesEveryMembership_AndNamesTheProviderThatDeletesForGood()
    {
        // Arrange
        var news = _harness.AddList(MailingListConfirmation.None);
        var offers = _harness.AddList(MailingListConfirmation.None);
        offers.ProviderName = Mailchimp;
        await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(news, "ada@example.com"), TestContext.Current.CancellationToken);
        await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(offers, "ada@example.com"), TestContext.Current.CancellationToken);
        await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(news, "bob@example.com"), TestContext.Current.CancellationToken);

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(EraseMailingListAddressTool.TheName, Build(), new() { ["email"] = "ADA@example.com" }));

        // Assert
        Assert.Equal(2, json.GetProperty("erased").GetInt32());
        Assert.Equal(Mailchimp, Assert.Single(json.GetProperty("providersAskedToDelete").EnumerateArray()).GetString());
        Assert.Contains("can never be imported there again", json.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal("bob@example.com", Assert.Single(_harness.Members.All).NormalizedEmail);
    }

    [Fact]
    public async Task GetMailingListSyncStatus_CountsTheWaitingAndFailedMembers_AndSaysAListOnTheSiteIsInSync()
    {
        // Arrange
        var local = _harness.AddList(MailingListConfirmation.None);
        var list = _harness.AddList(MailingListConfirmation.None);
        list.ProviderName = Mailchimp;
        var failed = (await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list, "ada@example.com"), TestContext.Current.CancellationToken)).Member;
        var waiting = (await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list, "bob@example.com"), TestContext.Current.CancellationToken)).Member;
        failed.SyncState = MailingListSyncState.Failed;
        failed.SyncError = "Mailchimp answered 400 Invalid Resource.";
        waiting.SyncState = MailingListSyncState.Pending;
        var services = Build();

        // Act
        var all = AgentToolTestContext.ReadJson(await InvokeAsync(GetMailingListSyncStatusTool.TheName, services, []));
        var onTheSite = AgentToolTestContext.ReadJson(await InvokeAsync(GetMailingListSyncStatusTool.TheName, services, new() { ["listId"] = local.ItemId }));

        // Assert
        var item = Assert.Single(all.GetProperty("items").EnumerateArray());

        Assert.Equal(list.ItemId, item.GetProperty("listId").GetString());
        Assert.Equal(1, item.GetProperty("failed").GetInt32());
        Assert.Equal(1, item.GetProperty("waiting").GetInt32());
        Assert.Equal("Mailchimp answered 400 Invalid Resource.", item.GetProperty("lastFailure").GetString());
        Assert.True(item.GetProperty("providerSetUp").GetBoolean());
        Assert.True(onTheSite.GetProperty("keptOnTheSite").GetBoolean());
    }

    [Fact]
    public void Startup_RegistersNineTools_WithTheApprovalsOfTheirRows_OnTheMailingListsFeature()
    {
        // Arrange
        string[] approved = [AddMailingListMemberTool.TheName, UnsubscribeMailingListMembersTool.TheName, ResendMailingListConfirmationTool.TheName, EraseMailingListAddressTool.TheName];

        // Act
        var tools = GetTools();
        var feature = typeof(MailingListsAIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();
        var required = typeof(MailingListsAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        Assert.Equal(9, tools.Count);

        foreach (var (name, tool) in tools)
        {
            Assert.Equal(name, Create(name).Name);
            Assert.False(string.IsNullOrWhiteSpace(tool.Title));
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.Equal("Mailing Lists", tool.Category);
            Assert.True(tool.IsSelectable());
            Assert.Equal(approved.Contains(name), tool.RequiresApproval);
        }

        Assert.Equal(MailingListsConstants.Features.MailingLists, feature.FeatureName);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
    }

    [Fact]
    public void MailingListKind_IsWrittenThroughTheEditor_AndNeverProjectsItsPropertiesOrWebhookSecrets()
    {
        // Arrange
        var services = new ServiceCollection();

        new MailingListsAIToolsStartup(new PassThroughLocalizer()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var kind = Assert.IsType<AIRecordKind<MailingList>>(provider.GetRequiredService<IOptions<AIRecordKindOptions>>().Value.Kinds["mailingList"]);
        var list = new MailingList { ItemId = "list-1", Name = "news", DisplayText = "News", ProviderName = Mailchimp, ConsentText = "Send me the news." };
        list.Put(new MailchimpListSettings { AudienceId = "aud123", WebhookId = "hook-1", WebhookUrlSecret = "url-secret-123", WebhookSigningSecret = "signing-secret-456" });

        // Act
        var projected = JsonSerializer.Serialize(kind.Projection(list));

        // Assert
        Assert.True(kind.CanWrite);
        Assert.Null(kind.EditorGroupId);
        Assert.Equal(MailingListsPermissions.ManageMailingLists, kind.Permission);
        Assert.Equal(MailingListsPermissions.ViewMailingListMembers, kind.ReadPermission);
        Assert.Contains("\"providerName\":\"Mailchimp\"", projected, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", projected, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("aud123", projected, StringComparison.Ordinal);
        Assert.DoesNotContain("Properties", projected, StringComparison.Ordinal);
    }

    [Fact]
    public void Agent_CarriesNineteenToolsAndNoSendTool_AndHandsNewslettersToTheSendingAgents()
    {
        // Arrange
        var services = new ServiceCollection();

        new MailingListsAIAgentStartup(new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<MailingListsAIAgentStartup>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        // Act
        var agent = provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents[MailingListsAIAgentStartup.AgentName];

        // Assert
        Assert.Equal(19, agent.ToolNames.Count);
        Assert.Contains(ListMailingListsTool.TheName, agent.ToolNames);
        Assert.Contains("testMailchimpConnection", agent.ToolNames);
        Assert.Contains("listCoupons", agent.ToolNames);
        Assert.DoesNotContain(agent.ToolNames, name => name.StartsWith("send", StringComparison.Ordinal));
        Assert.Contains("sendMarketingCampaign", agent.Instructions, StringComparison.Ordinal);
        Assert.Contains("sendMessagingBroadcast", agent.Instructions, StringComparison.Ordinal);
        Assert.Equal("Mailing Lists Agent", agent.DisplayText);
        Assert.Contains(AIFeatureIds.Agent, typeof(MailingListsAIAgentStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single().RequiredFeatureNames);
    }

    internal static AIFunction Create(string toolName)
        => toolName switch
        {
            ListMailingListsTool.TheName => new ListMailingListsTool(),
            ListMailingListMembersTool.TheName => new ListMailingListMembersTool(),
            GetMailingListMemberTool.TheName => new GetMailingListMemberTool(),
            AddMailingListMemberTool.TheName => new AddMailingListMemberTool(),
            UnsubscribeMailingListMembersTool.TheName => new UnsubscribeMailingListMembersTool(),
            ResendMailingListConfirmationTool.TheName => new ResendMailingListConfirmationTool(),
            RetryMailingListSyncTool.TheName => new RetryMailingListSyncTool(),
            EraseMailingListAddressTool.TheName => new EraseMailingListAddressTool(),
            GetMailingListSyncStatusTool.TheName => new GetMailingListSyncStatusTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "Unknown tool."),
        };

    private static IReadOnlyDictionary<string, AIToolDefinitionEntry> GetTools()
    {
        var services = new ServiceCollection();

        new MailingListsAIToolsStartup(new PassThroughLocalizer()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
    }

    private async Task<(MailingList List, MailingListMember Member)> SubscribedAsync()
    {
        var list = _harness.AddList(MailingListConfirmation.None);
        var member = (await _harness.Service.SubscribeAsync(MailingListServiceHarness.SignUp(list, "ada@example.com"), TestContext.Current.CancellationToken)).Member;

        return (list, member);
    }

    private Dictionary<string, object> Arguments(string toolName, MailingList list)
    {
        var memberId = _harness.Members.All.First().ItemId;

        return toolName switch
        {
            ListMailingListMembersTool.TheName => new() { ["listId"] = list.ItemId },
            GetMailingListMemberTool.TheName => new() { ["memberId"] = memberId },
            AddMailingListMemberTool.TheName => new() { ["listId"] = list.ItemId, ["email"] = "new@example.com", ["whereAgreed"] = "Trade fair", ["holdsConsent"] = true },
            UnsubscribeMailingListMembersTool.TheName => new() { ["memberIds"] = new[] { memberId } },
            ResendMailingListConfirmationTool.TheName => new() { ["memberIds"] = new[] { memberId } },
            RetryMailingListSyncTool.TheName => new() { ["memberIds"] = new[] { memberId } },
            EraseMailingListAddressTool.TheName => new() { ["email"] = "ada@example.com" },
            _ => [],
        };
    }

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        services.AddSingleton(_harness.Lists.Object);
        services.AddSingleton<IMailingListMemberStore>(_harness.Members);
        services.AddSingleton<IMailingListMemberService>(_harness.Service);
        services.AddSingleton(_providers.Object);
        services.AddSingleton<IMailingListProfileFieldProvider>(new WelcomeCodeFields());

        return services.BuildServiceProvider();
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
        => AgentToolTestContext.InvokeAsync(Create(toolName), services, arguments);

    private static IMailingListProvider Provider(string name)
    {
        var provider = new Mock<IMailingListProvider>();

        provider.SetupGet(value => value.Name).Returns(name);
        provider.SetupGet(value => value.DisplayName).Returns(new LocalizedString(name, name));
        provider.Setup(value => value.IsConfiguredAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);

        return provider.Object;
    }

    private sealed class WelcomeCodeFields : IMailingListProfileFieldProvider
    {
        public IEnumerable<MailingListProfileField> GetFields()
        {
            yield return new MailingListProfileField("WelcomeCode", new LocalizedString("WelcomeCode", "Welcome code"));
        }
    }
}
