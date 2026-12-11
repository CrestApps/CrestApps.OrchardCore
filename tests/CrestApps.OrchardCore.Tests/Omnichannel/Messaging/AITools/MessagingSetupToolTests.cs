using System.Globalization;
using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.Omnichannel.Messaging.AI;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using CrestApps.OrchardCore.Outreach;
using CrestApps.OrchardCore.Outreach.Models;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.AITools;

/// <summary>
/// The messaging tools of issue #1412's part C7: reply templates, a broadcast to an audience such as a mailing list, the
/// broadcast list's progress, and the agents who text from an address, each through the rules of its page.
/// </summary>
public sealed class MessagingSetupToolTests
{
    private readonly MessagingToolHarness _harness = new();
    private readonly Mock<IOutreachAudienceProvider> _mailingLists = new();

    public MessagingSetupToolTests()
    {
        _mailingLists.SetupGet(provider => provider.Name).Returns("MailingList");
        _mailingLists.SetupGet(provider => provider.DisplayName).Returns("Mailing lists");
        _mailingLists.Setup(provider => provider.Supports(It.IsAny<string>())).Returns(true);
        _mailingLists.Setup(provider => provider.CanSendAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _mailingLists.Setup(provider => provider.FindAsync("list-1", It.IsAny<CancellationToken>())).ReturnsAsync(new OutreachAudienceOption("list-1", "Monthly news", true));

        _harness.Configure = services =>
        {
            services.AddSingleton(_mailingLists.Object);

            var users = new Mock<UserManager<IUser>>(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);
            var omar = new User { UserId = "user-omar", UserName = "omar" };
            users.Setup(manager => manager.FindByIdAsync(It.IsAny<string>())).ReturnsAsync((string id) => id == omar.UserId ? omar : null);
            users.Setup(manager => manager.FindByNameAsync("omar")).ReturnsAsync(omar);
            users.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserId);
            users.Setup(manager => manager.GetUserNameAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserName);
            services.AddSingleton(users.Object);
            services.AddSingleton(Options.Create(new OmnichannelAddressOptions()));
        };
    }

    [Fact]
    public async Task ListMessagingReplyTemplates_ListsTheWorkspacesTemplatesAndFiltersThem()
    {
        _harness.Templates.Items.Add(new MessageTemplate { ItemId = "template-1", Name = "Greeting", Body = "Hello there" });
        _harness.Templates.Items.Add(new MessageTemplate { ItemId = "template-2", Name = "Closing", Body = "Goodbye" });

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ListMessagingReplyTemplatesTool(), _harness.Build(), new Dictionary<string, object> { ["search"] = "hello" }));

        var template = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal("template-1", template.GetProperty("id").GetString());
        Assert.Equal("Hello there", template.GetProperty("text").GetString());
    }

    [Fact]
    public async Task ListMessagingReplyTemplates_RefusesACallerWithoutTheWorkspace()
    {
        var result = await AgentToolTestContext.InvokeAsync(new ListMessagingReplyTemplatesTool(), _harness.Build(authorize: (_, _) => false), []);

        Assert.Equal(MessagingToolBaseNotAllowed, result);
    }

    [Fact]
    public async Task SendMessagingBroadcast_QueuesABroadcastToAMailingList()
    {
        AddSmsLine();

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SendMessagingBroadcastTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["name"] = "December news",
            ["fromAddressId"] = "line-1",
            ["audienceId"] = "list-1",
            ["body"] = "Our hours change next week.",
        }));

        Assert.True(result.GetProperty("queued").GetBoolean());
        var broadcast = Assert.Single(_harness.Broadcasts.Items);
        Assert.Equal("MailingList", broadcast.AudienceProvider);
        Assert.Equal("list-1", broadcast.AudienceId);
        Assert.Empty(broadcast.Recipients);
        Assert.Equal(MessagingBroadcastStatus.Queued, broadcast.Status);
    }

    [Fact]
    public async Task SendMessagingBroadcast_RefusesAnAudienceTheUserMayNotSendTo()
    {
        AddSmsLine();
        _mailingLists.Setup(provider => provider.CanSendAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await AgentToolTestContext.InvokeAsync(new SendMessagingBroadcastTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["name"] = "December news",
            ["fromAddressId"] = "line-1",
            ["audienceId"] = "list-1",
            ["body"] = "Our hours change next week.",
        });

        Assert.StartsWith("Nothing was queued: no audience you may send to has the ID 'list-1'", result);
        Assert.Empty(_harness.Broadcasts.Items);
    }

    [Fact]
    public async Task SendMessagingBroadcast_RefusesContactsAndAnAudienceTogether()
    {
        AddSmsLine();

        var result = await AgentToolTestContext.InvokeAsync(new SendMessagingBroadcastTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["name"] = "December news",
            ["fromAddressId"] = "line-1",
            ["audienceId"] = "list-1",
            ["contactIds"] = new[] { "contact-1" },
            ["body"] = "Our hours change next week.",
        });

        Assert.Equal("Nothing was queued: give either contactIds or audienceId, not both.", result);
        Assert.Empty(_harness.Broadcasts.Items);
    }

    [Fact]
    public async Task ListMessagingBroadcasts_ShowsTheAudienceAndTheMessagesStillWaiting()
    {
        _harness.Broadcasts.Items.Add(new MessagingBroadcast
        {
            ItemId = "broadcast-1",
            Name = "December news",
            Channel = "SMS",
            Status = MessagingBroadcastStatus.Running,
            AudienceProvider = "MailingList",
            AudienceId = "list-1",
            SentCount = 10,
            QueuedCount = 4,
            CreatedUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
        });

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ListMessagingBroadcastsTool(), _harness.Build(), []));

        var broadcast = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal("list-1", broadcast.GetProperty("audience").GetProperty("id").GetString());
        Assert.Equal(4, broadcast.GetProperty("waitingCount").GetInt32());
        Assert.Equal(6, broadcast.GetProperty("sentCount").GetInt32());
    }

    [Fact]
    public async Task SetTextingAgents_SetsTheAgentsWhoTextFromAnAddress()
    {
        var line = AddSmsLine();

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SetTextingAgentsTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["addressId"] = "line-1",
            ["agents"] = new[] { "omar" },
        }));

        Assert.Equal("omar", Assert.Single(result.GetProperty("textingAgents").EnumerateArray()).GetString());
        Assert.True(line.TryGet<CrestApps.OrchardCore.ContactCenter.Core.Models.MessagingLineSettings>(out var settings));
        Assert.Equal(["user-omar"], settings.UserIds);
        Assert.Single(_harness.Endpoints.Updated);
    }

    [Fact]
    public async Task SetTextingAgents_RefusesAnUnknownUserAndACallerWithoutManageChannelEndpoints()
    {
        AddSmsLine();

        var unknown = await AgentToolTestContext.InvokeAsync(new SetTextingAgentsTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["addressId"] = "line-1",
            ["agents"] = new[] { "nobody" },
        });
        var notAllowed = await AgentToolTestContext.InvokeAsync(new SetTextingAgentsTool(), _harness.Build(authorize: (permission, _) => permission.Name != OmnichannelConstants.Permissions.ManageChannelEndpoints.Name), new Dictionary<string, object>
        {
            ["addressId"] = "line-1",
            ["agents"] = new[] { "omar" },
        });

        Assert.Equal("Nothing was saved: no user has the ID or user name 'nobody'.", unknown);
        Assert.Equal(MessagingToolBaseNotAllowed, notAllowed);
        Assert.Empty(_harness.Endpoints.Updated);
    }

    [Fact]
    public void MessagingSetupStartup_RegistersItsToolsAndTheRoutingRuleKind()
    {
        var services = new ServiceCollection();
        new MessagingSetupAIToolsStartup(new PassThroughLocalizer<MessagingSetupAIToolsStartup>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var kinds = provider.GetRequiredService<IOptions<CrestApps.OrchardCore.AI.Records.AIRecordKindOptions>>().Value;

        Assert.Equal([SaveMessagingEntryPointSettingsTool.TheName, SetTextingAgentsTool.TheName], tools.Keys.Order(StringComparer.Ordinal));
        Assert.All(tools.Values, tool => Assert.False(string.IsNullOrWhiteSpace(tool.Description)));
        Assert.Contains(AIFeatureIds.Agent, ((RequireFeaturesAttribute)Attribute.GetCustomAttribute(typeof(MessagingSetupAIToolsStartup), typeof(RequireFeaturesAttribute))).RequiredFeatureNames);
        Assert.NotNull(kinds);
    }

    private const string MessagingToolBaseNotAllowed = "You are not allowed to use this function.";

    private OmnichannelChannelEndpoint AddSmsLine()
    {
        var line = new OmnichannelChannelEndpoint
        {
            ItemId = "line-1",
            DisplayText = "Main line",
            Value = "+15550100000",
            AddressType = OmnichannelAddressTypes.PhoneNumber,
            Capabilities = ["SMS"],
        };

        _harness.Endpoints.Items.Add(line);

        return line;
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
