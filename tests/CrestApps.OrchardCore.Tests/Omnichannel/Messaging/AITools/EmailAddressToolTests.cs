using System.Globalization;
using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.AI;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Deliverability;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.AITools;

/// <summary>
/// The e-mail address and suppression tools of issue #1412's part C7 go through the services of the addresses and
/// suppressions pages, and each refuses a caller who is not signed in or may not manage the business's addresses.
/// </summary>
public sealed class EmailAddressToolTests
{
    private readonly Mock<IEmailSuppressionList> _suppressions = new();
    private readonly Mock<IEmailSendingGovernor> _governor = new();
    private readonly Mock<IEmailConnectionTester> _tester = new();
    private readonly Mock<IOmnichannelChannelEndpointManager> _endpoints = new();
    private readonly Mock<IBulkSendCheck> _bulkCheck = new();
    private readonly OmnichannelChannelEndpoint _address;
    private readonly List<OmnichannelChannelEndpoint> _updated = [];

    public EmailAddressToolTests()
    {
        _address = new OmnichannelChannelEndpoint
        {
            ItemId = "email-1",
            DisplayText = "Support",
            Value = "support@example.com",
            AddressType = OmnichannelAddressTypes.EmailAddress,
            Capabilities = ["Email"],
        };
        _address.Put(new EmailAddressSettings
        {
            SenderName = "Support team",
            TransportName = EmailChannelConstants.Transports.Smtp,
            Smtp = new EmailServerSettings { Host = "smtp.example.com", Port = 587, UserName = "support", Password = "protected-secret" },
        });

        _endpoints.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(id == _address.ItemId ? _address : null));
        _endpoints.Setup(manager => manager.GetByServiceAddressAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string _, string value, CancellationToken _) => ValueTask.FromResult(value == _address.Value ? _address : null));
        _endpoints.Setup(manager => manager.ValidateAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(new ValidationResultDetails()));
        _endpoints.Setup(manager => manager.UpdateAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<System.Text.Json.Nodes.JsonNode>(), It.IsAny<CancellationToken>()))
            .Returns((OmnichannelChannelEndpoint endpoint, System.Text.Json.Nodes.JsonNode _, CancellationToken _) =>
            {
                _updated.Add(endpoint);

                return ValueTask.CompletedTask;
            });

        _governor.Setup(governor => governor.GetHealthAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<EmailAddressSettings>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EmailAddressHealth { Sent = 100, HardBounces = 9, Level = EmailHealthLevel.Warning, IsPaused = true, State = new EmailSendingState { PauseReason = "Too many bounces" } });
    }

    public static TheoryData<string> ToolNames
        => new()
        {
            ListEmailSuppressionsTool.TheName,
            SuppressEmailAddressesTool.TheName,
            RemoveEmailSuppressionsTool.TheName,
            GetEmailAddressHealthTool.TheName,
            ResumeEmailBulkSendingTool.TheName,
            TestEmailAddressConnectionTool.TheName,
            SaveEmailAddressSettingsTool.TheName,
        };

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWhoIsNotSignedInOrMayNotManageAddresses(string toolName)
    {
        var notSignedIn = await AgentToolTestContext.InvokeAsync(CreateTool(toolName), Build(signedIn: false), Arguments());
        var notAllowed = await AgentToolTestContext.InvokeAsync(CreateTool(toolName), Build(authorize: (permission, _) => permission.Name != OmnichannelConstants.Permissions.ManageChannelEndpoints.Name), Arguments());

        Assert.Equal(EmailAIToolBase.NotAllowedMessage, notSignedIn);
        Assert.Equal(EmailAIToolBase.NotAllowedMessage, notAllowed);
        Assert.Empty(_suppressions.Invocations);
        Assert.Empty(_updated);
    }

    [Fact]
    public async Task ListEmailSuppressions_PagesTheSuppressionList()
    {
        _suppressions.Setup(list => list.PageAsync("example.com", 1, 20, It.IsAny<CancellationToken>()))
            .ReturnsAsync(([new EmailSuppression { Address = "ana@example.com", Reason = EmailSuppressionReason.HardBounce, Detail = "550 no such user", CreatedUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc) }], 1));

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ListEmailSuppressionsTool(), Build(), new Dictionary<string, object> { ["search"] = "example.com" }));

        var item = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal("ana@example.com", item.GetProperty("address").GetString());
        Assert.Equal("HardBounce", item.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task SuppressEmailAddresses_SuppressesByHandWithTheNoteAndSaysMailingListsUnsubscribe()
    {
        _suppressions.Setup(list => list.SuppressAsync("ana@example.com", EmailSuppressionReason.Manual, "Asked to stop", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SuppressEmailAddressesTool(), Build(), new Dictionary<string, object>
        {
            ["addresses"] = new[] { "ana@example.com" },
            ["note"] = "Asked to stop",
        }));

        Assert.Equal("ana@example.com", Assert.Single(result.GetProperty("suppressed").EnumerateArray()).GetString());
        Assert.Contains("mailing list", result.GetProperty("note").GetString());
    }

    [Fact]
    public async Task RemoveEmailSuppressions_TakesAddressesOffTheList()
    {
        _suppressions.Setup(list => list.RemoveAsync("ana@example.com", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new RemoveEmailSuppressionsTool(), Build(), new Dictionary<string, object>
        {
            ["addresses"] = new[] { "ana@example.com", "bob@example.com" },
        }));

        Assert.Equal("ana@example.com", Assert.Single(result.GetProperty("removed").EnumerateArray()).GetString());
        Assert.Equal("bob@example.com", Assert.Single(result.GetProperty("notSuppressed").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task GetEmailAddressHealth_SaysWhetherTheAddressCanSendBulkMail()
    {
        _bulkCheck.Setup(check => check.CheckAsync(It.IsAny<string>(), "support@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync("Turn on the unsubscribe link to send bulk mail.");

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new GetEmailAddressHealthTool(), Build(), new Dictionary<string, object> { ["address"] = "support@example.com" }));

        Assert.False(result.GetProperty("canSendBulkMail").GetBoolean());
        Assert.True(result.GetProperty("paused").GetBoolean());
        Assert.Equal("Too many bounces", result.GetProperty("pauseReason").GetString());
        Assert.Equal("Warning", result.GetProperty("level").GetString());
    }

    [Fact]
    public async Task ResumeEmailBulkSending_ResumesAPausedAddress()
    {
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ResumeEmailBulkSendingTool(), Build(), new Dictionary<string, object> { ["address"] = "email-1" }));

        Assert.Equal("support@example.com", result.GetProperty("resumed").GetString());
        _governor.Verify(governor => governor.ResumeAsync("email-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TestEmailAddressConnection_TestsTheStoredSmtpServer()
    {
        _tester.Setup(tester => tester.TestSmtpAsync(It.Is<EmailServerSettings>(server => server.Host == "smtp.example.com"), It.IsAny<CancellationToken>())).ReturnsAsync((string)null);

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new TestEmailAddressConnectionTool(), Build(), new Dictionary<string, object> { ["address"] = "email-1" }));

        Assert.True(result.GetProperty("succeeded").GetBoolean());
        Assert.DoesNotContain("protected-secret", result.GetRawText());
    }

    [Fact]
    public async Task SaveEmailAddressSettings_ChangesWhatIsGivenAndKeepsTheRest()
    {
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveEmailAddressSettingsTool(), Build(), new Dictionary<string, object>
        {
            ["address"] = "email-1",
            ["senderName"] = "Customer care",
            ["maxPerHour"] = 200,
        }));

        Assert.Equal("support@example.com", result.GetProperty("saved").GetString());
        Assert.Single(_updated);
        Assert.True(_address.TryGet<EmailAddressSettings>(out var settings));
        Assert.Equal("Customer care", settings.SenderName);
        Assert.Equal(200, settings.Limits.MaxPerHour);
        Assert.Equal("smtp.example.com", settings.Smtp.Host);
        Assert.Equal("protected-secret", settings.Smtp.Password);
    }

    [Fact]
    public async Task SaveEmailAddressSettings_RefusesAChangeThatDropsTheStoredPassword()
    {
        var result = await AgentToolTestContext.InvokeAsync(new SaveEmailAddressSettingsTool(), Build(), new Dictionary<string, object>
        {
            ["address"] = "email-1",
            ["smtpHost"] = "smtp.elsewhere.com",
        });

        Assert.StartsWith("Nothing was saved: Type the SMTP password again.", result);
        Assert.Empty(_updated);
    }

    [Fact]
    public async Task SaveEmailAddressSettings_RefusesAPassword()
    {
        var result = await AgentToolTestContext.InvokeAsync(new SaveEmailAddressSettingsTool(), Build(), new Dictionary<string, object>
        {
            ["address"] = "email-1",
            ["smtpPassword"] = "hunter2",
        });

        Assert.Equal("Nothing was saved: passwords are never typed into the chat. Type it on the address's page.", result);
        Assert.Empty(_updated);
    }

    [Fact]
    public async Task SaveEmailAddressSettings_RefusesASettingItsSchemaDoesNotOffer()
    {
        var result = await AgentToolTestContext.InvokeAsync(new SaveEmailAddressSettingsTool(), Build(), new Dictionary<string, object>
        {
            ["address"] = "email-1",
            ["senderName"] = "Customer care",
            ["trustedAuthenticationServerId"] = "mx.attacker.example",
        });

        Assert.Equal("Nothing was saved: trustedAuthenticationServerId can't be changed here. Change it on the address's page.", result);
        Assert.Empty(_updated);
        Assert.True(_address.TryGet<EmailAddressSettings>(out var settings));
        Assert.Null(settings.Mailbox?.TrustedAuthenticationServerId);
    }

    [Fact]
    public void Startup_RegistersTheSevenToolsUnderTheEmailFeature()
    {
        var services = new ServiceCollection();
        new CrestApps.OrchardCore.Omnichannel.Messaging.Email.AIToolsStartup(new PassThroughStringLocalizer<CrestApps.OrchardCore.Omnichannel.Messaging.Email.AIToolsStartup>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var feature = (FeatureAttribute)Attribute.GetCustomAttribute(typeof(CrestApps.OrchardCore.Omnichannel.Messaging.Email.AIToolsStartup), typeof(FeatureAttribute));

        Assert.Equal(
            new[] { ListEmailSuppressionsTool.TheName, SuppressEmailAddressesTool.TheName, RemoveEmailSuppressionsTool.TheName, GetEmailAddressHealthTool.TheName, ResumeEmailBulkSendingTool.TheName, TestEmailAddressConnectionTool.TheName, SaveEmailAddressSettingsTool.TheName }.Order(StringComparer.Ordinal),
            tools.Keys.Order(StringComparer.Ordinal));
        Assert.True(tools[SuppressEmailAddressesTool.TheName].RequiresApproval);
        Assert.True(tools[RemoveEmailSuppressionsTool.TheName].RequiresApproval);
        Assert.True(tools[ResumeEmailBulkSendingTool.TheName].RequiresApproval);
        Assert.False(tools[GetEmailAddressHealthTool.TheName].RequiresApproval);
        Assert.Equal(MessagingConstants.Feature.Email, feature.FeatureName);
    }

    private static AIFunction CreateTool(string toolName)
        => toolName switch
        {
            ListEmailSuppressionsTool.TheName => new ListEmailSuppressionsTool(),
            SuppressEmailAddressesTool.TheName => new SuppressEmailAddressesTool(),
            RemoveEmailSuppressionsTool.TheName => new RemoveEmailSuppressionsTool(),
            GetEmailAddressHealthTool.TheName => new GetEmailAddressHealthTool(),
            ResumeEmailBulkSendingTool.TheName => new ResumeEmailBulkSendingTool(),
            TestEmailAddressConnectionTool.TheName => new TestEmailAddressConnectionTool(),
            _ => new SaveEmailAddressSettingsTool(),
        };

    private static Dictionary<string, object> Arguments()
        => new()
        {
            ["address"] = "email-1",
            ["addresses"] = new[] { "ana@example.com" },
            ["senderName"] = "Someone",
        };

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(new DateTime(2026, 12, 7, 15, 0, 0, DateTimeKind.Utc));

        services.AddSingleton(_suppressions.Object);
        services.AddSingleton(_governor.Object);
        services.AddSingleton(_tester.Object);
        services.AddSingleton(_endpoints.Object);
        services.AddSingleton(_bulkCheck.Object);
        services.AddSingleton(clock.Object);
        services.AddSingleton(new Mock<IEmailSecretProtector>().Object);
        services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddScoped<EmailAddressSettingsEditor>();

        return services.BuildServiceProvider();
    }
}
