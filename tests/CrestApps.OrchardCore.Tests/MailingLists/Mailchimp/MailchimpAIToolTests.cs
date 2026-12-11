using System.Net;
using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Mailchimp;
using CrestApps.OrchardCore.MailingLists.Mailchimp.AI;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Models;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using YesSqlSession = YesSql.ISession;
using PassThroughLocalizer = CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<CrestApps.OrchardCore.MailingLists.Mailchimp.MailchimpAIToolsStartup>;

namespace CrestApps.OrchardCore.Tests.MailingLists.Mailchimp;

/// <summary>
/// The Mailchimp actions run in one service that the settings page, the list's Mailchimp card and the AI tools share: the
/// connection test, the audiences, a merge field and a list's webhook. The tools need the permission of the page they
/// mirror, never return the API key or a webhook secret, and the ones that change the audience ask for approval.
/// </summary>
public sealed class MailchimpAIToolTests : IDisposable
{
    private const string AudienceId = MailchimpTestContext.AudienceId;
    private const string Lists = "/3.0/lists";
    private const string MergeFields = "/3.0/lists/" + AudienceId + "/merge-fields";
    private const string Webhooks = "/3.0/lists/" + AudienceId + "/webhooks";

    private readonly MailchimpTestContext _mailchimp = new();
    private readonly Mock<IMailingListManager> _lists = new();
    private readonly IDataProtectionProvider _dataProtection = new EphemeralDataProtectionProvider();
    private readonly MailingList _list = MailchimpTestContext.List(configure: settings => settings.MergeFields["WelcomeCode"] = "OFFER");

    public MailchimpAIToolTests()
    {
        _lists.Setup(manager => manager.FindByIdAsync(_list.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(_list);
    }

    public static TheoryData<string, string> ToolPermissions => new()
    {
        { TestMailchimpConnectionTool.TheName, MailingListsPermissions.ManageMailingListSettings.Name },
        { ListMailchimpAudiencesTool.TheName, MailingListsPermissions.ManageMailingLists.Name },
        { RegisterMailchimpWebhookTool.TheName, MailingListsPermissions.ManageMailingLists.Name },
        { CreateMailchimpMergeFieldTool.TheName, MailingListsPermissions.ManageMailingLists.Name },
    };

    [Fact]
    public async Task TestConnection_SaysWhetherMailchimpAnswered_RefusedOrCouldNotBeReached()
    {
        // Arrange
        _mailchimp.Handler.Answer(HttpMethod.Get, "/3.0/ping", """{"health_status":"Everything's Chimpy!"}""");

        using var refusing = new MailchimpTestContext();
        refusing.Handler.Problem(HttpMethod.Get, "/3.0/ping", HttpStatusCode.Unauthorized, "API Key Invalid", "Your API key may be invalid.");

        using var unreachable = new MailchimpTestContext();
        unreachable.Handler.Throw(HttpMethod.Get, "/3.0/ping", new HttpRequestException("No route to host"));

        // Act
        var worked = await Service().TestConnectionAsync(TestContext.Current.CancellationToken);
        var refused = await Service(context: refusing).TestConnectionAsync(TestContext.Current.CancellationToken);
        var lost = await Service(context: unreachable).TestConnectionAsync(TestContext.Current.CancellationToken);
        var notSetUp = await Service(configured: false).TestConnectionAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailchimpAdminOutcome.Succeeded, worked.Outcome);
        Assert.Equal("us21.api.mailchimp.com", worked.Host);
        Assert.Equal(MailchimpAdminOutcome.Refused, refused.Outcome);
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        Assert.Equal("API Key Invalid", refused.Title);
        Assert.Equal(MailchimpAdminOutcome.Unreachable, lost.Outcome);
        Assert.Equal(MailchimpAdminOutcome.NotConfigured, notSetUp.Outcome);
    }

    [Fact]
    public async Task CreateMergeField_AddsTheListsMergeField_OnceOnly_AndRefusesAFieldTheListDoesNotMap()
    {
        // Arrange
        _mailchimp.Handler.Answer(HttpMethod.Get, MergeFields, """{"merge_fields":[{"tag":"FNAME"}]}""");
        _mailchimp.Handler.Answer(HttpMethod.Post, MergeFields, """{"tag":"OFFER"}""");

        using var already = new MailchimpTestContext();
        already.Handler.Answer(HttpMethod.Get, MergeFields, """{"merge_fields":[{"tag":"OFFER"}]}""");

        // Act
        var created = await Service().CreateMergeFieldAsync(_list.ItemId, "WelcomeCode", TestContext.Current.CancellationToken);
        var exists = await Service(context: already).CreateMergeFieldAsync(_list.ItemId, "WelcomeCode", TestContext.Current.CancellationToken);
        var unmapped = await Service().CreateMergeFieldAsync(_list.ItemId, "WelcomeCodeExpires", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailchimpAdminOutcome.Succeeded, created.Outcome);
        Assert.Equal("OFFER", created.MergeTag);
        Assert.Equal("OFFER", Assert.Single(_mailchimp.Handler.CallsTo(HttpMethod.Post, MergeFields)).Body["tag"].GetValue<string>());
        Assert.Equal(MailchimpAdminOutcome.AlreadyDone, exists.Outcome);
        Assert.Empty(already.Handler.CallsTo(HttpMethod.Post, MergeFields));
        Assert.Equal(MailchimpAdminOutcome.InvalidMergeTag, unmapped.Outcome);
    }

    [Fact]
    public async Task RegisterWebhook_ReplacesTheOldWebhook_AndKeepsItsSecretsProtected()
    {
        // Arrange
        var settings = _list.GetMailchimpSettings();
        settings.WebhookId = "hook-old";
        settings.WebhookUrlSecret = "old";
        _list.Put(settings);
        _mailchimp.Handler.Answer(HttpMethod.Delete, Webhooks + "/hook-old", string.Empty, HttpStatusCode.NoContent);
        _mailchimp.Handler.Answer(HttpMethod.Post, Webhooks, """{"id":"hook-new","secret":"signing-123"}""");

        // Act
        var result = await Service().RegisterWebhookAsync(_list.ItemId, TestContext.Current.CancellationToken);

        // Assert
        var kept = _list.GetMailchimpSettings();
        var url = Assert.Single(_mailchimp.Handler.CallsTo(HttpMethod.Post, Webhooks)).Body["url"].GetValue<string>();

        Assert.Equal(MailchimpAdminOutcome.Succeeded, result.Outcome);
        Assert.True(result.WebhookSigned);
        Assert.Equal("shop.example.com", result.Host);
        Assert.Single(_mailchimp.Handler.CallsTo(HttpMethod.Delete, Webhooks + "/hook-old"));
        Assert.StartsWith("https://shop.example.com/mailing-lists/mailchimp/webhooks/list-1/", url, StringComparison.Ordinal);
        Assert.Equal("hook-new", kept.WebhookId);
        Assert.NotEqual("signing-123", kept.WebhookSigningSecret);
        Assert.Equal("signing-123", _dataProtection.UnprotectSetting(MailchimpConstants.WebhookSecretPurpose, kept.WebhookSigningSecret));
        Assert.EndsWith("/" + _dataProtection.UnprotectSetting(MailchimpConstants.WebhookSecretPurpose, kept.WebhookUrlSecret), url, StringComparison.Ordinal);
        _lists.Verify(manager => manager.UpdateAsync(_list, It.IsAny<System.Text.Json.Nodes.JsonNode>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task RegisterWebhook_RefusesAListNotInMailchimp_AndASiteWithoutABaseUrl()
    {
        // Arrange
        var local = new MailingList { ItemId = "list-2", Name = "local", DisplayText = "Local news" };
        _lists.Setup(manager => manager.FindByIdAsync(local.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(local);

        // Act
        var notMailchimp = await Service().RegisterWebhookAsync(local.ItemId, TestContext.Current.CancellationToken);
        var noBaseUrl = await Service(baseUrl: null).RegisterWebhookAsync(_list.ItemId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(MailchimpAdminOutcome.NotMailchimpList, notMailchimp.Outcome);
        Assert.Equal(MailchimpAdminOutcome.NoSiteUrl, noBaseUrl.Outcome);
        Assert.Empty(_mailchimp.Handler.Calls);
    }

    [Theory]
    [MemberData(nameof(ToolPermissions))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn_OrLacksThePermissionOfItsPage(string toolName, string permission)
    {
        // Arrange
        var anonymous = Build(signedIn: false);
        var withoutPermission = Build(authorize: (asked, _) => asked.Name != permission);

        // Act
        var notSignedIn = await InvokeAsync(toolName, anonymous, Arguments(toolName));
        var refused = await InvokeAsync(toolName, withoutPermission, Arguments(toolName));

        // Assert
        Assert.Equal(MailingListsAIToolBase.NotAllowedMessage, notSignedIn);
        Assert.Equal(MailingListsAIToolBase.NotAllowedMessage, refused);
        Assert.Equal(permission, Assert.Single(withoutPermission.GetRequiredService<FakeAuthorizationService>().Checks).Permission);
        Assert.Empty(_mailchimp.Handler.Calls);
    }

    [Fact]
    public async Task TestMailchimpConnection_AnswersInPlainWords_AndNeverShowsTheKey()
    {
        // Arrange
        _mailchimp.Handler.Answer(HttpMethod.Get, "/3.0/ping", """{"health_status":"Everything's Chimpy!"}""");

        // Act
        var result = await InvokeAsync(TestMailchimpConnectionTool.TheName, Build(), []);

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("works").GetBoolean());
        Assert.Equal("Mailchimp answered at us21.api.mailchimp.com: the settings work.", json.GetProperty("message").GetString());
        Assert.DoesNotContain(FixedMailchimpCredentials.Us21.ApiKey, result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListMailchimpAudiences_GivesTheAudienceIds()
    {
        // Arrange
        _mailchimp.Handler.Answer(HttpMethod.Get, Lists, """{"lists":[{"id":"aud123","name":"Newsletter"},{"id":"aud456","name":"Customers"}]}""");

        // Act
        var json = AgentToolTestContext.ReadJson(await InvokeAsync(ListMailchimpAudiencesTool.TheName, Build(), []));

        // Assert
        Assert.Equal(["aud456", "aud123"], json.GetProperty("audiences").EnumerateArray().Select(audience => audience.GetProperty("id").GetString()));
    }

    [Fact]
    public async Task RegisterMailchimpWebhook_CommitsTheList_AndNeverReturnsTheSecrets()
    {
        // Arrange
        _mailchimp.Handler.Answer(HttpMethod.Post, Webhooks, """{"id":"hook-new","secret":"signing-123"}""");
        var session = new Mock<YesSqlSession>();

        // Act
        var result = await InvokeAsync(RegisterMailchimpWebhookTool.TheName, Build(session: session.Object), new() { ["listId"] = _list.ItemId });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("registered").GetBoolean());
        Assert.True(json.GetProperty("signed").GetBoolean());
        Assert.DoesNotContain("signing-123", result, StringComparison.Ordinal);
        Assert.DoesNotContain(_list.GetMailchimpSettings().WebhookUrlSecret, result, StringComparison.Ordinal);
        session.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once());
    }

    [Fact]
    public async Task CreateMailchimpMergeField_SaysWhatToSetFirst_ForAFieldTheListDoesNotMap()
    {
        // Act
        var result = await InvokeAsync(CreateMailchimpMergeFieldTool.TheName, Build(), new() { ["listId"] = _list.ItemId, ["field"] = "WelcomeCodeExpires" });
        var missing = await InvokeAsync(CreateMailchimpMergeFieldTool.TheName, Build(), new() { ["listId"] = "nope", ["field"] = "WelcomeCode" });

        // Assert
        Assert.StartsWith("Nothing was done: the list's Mailchimp card names no valid merge field for 'WelcomeCodeExpires'.", result, StringComparison.Ordinal);
        Assert.Equal("Nothing was done: no mailing list has the id 'nope'. Use listMailingLists to find it.", missing);
        Assert.Empty(_mailchimp.Handler.Calls);
    }

    [Fact]
    public void Startup_RegistersFourTools_TheAudienceChangesAskingForApproval_OnTheMailchimpFeature()
    {
        // Arrange
        var services = new ServiceCollection();

        new MailchimpAIToolsStartup(new PassThroughLocalizer()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        // Act
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var feature = typeof(MailchimpAIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();
        var required = typeof(MailchimpAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        Assert.Equal(4, tools.Count);

        foreach (var (name, tool) in tools)
        {
            Assert.Equal(name, Create(name).Name);
            Assert.False(string.IsNullOrWhiteSpace(tool.Title));
            Assert.False(string.IsNullOrWhiteSpace(tool.Description));
            Assert.Equal("Mailing Lists", tool.Category);
            Assert.True(tool.IsSelectable());
            Assert.Equal(name is RegisterMailchimpWebhookTool.TheName or CreateMailchimpMergeFieldTool.TheName, tool.RequiresApproval);
        }

        Assert.Equal(MailchimpConstants.Features.Mailchimp, feature.FeatureName);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
    }

    public void Dispose()
        => _mailchimp.Dispose();

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName switch
        {
            RegisterMailchimpWebhookTool.TheName => new() { ["listId"] = "list-1" },
            CreateMailchimpMergeFieldTool.TheName => new() { ["listId"] = "list-1", ["field"] = "WelcomeCode" },
            _ => [],
        };

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            TestMailchimpConnectionTool.TheName => new TestMailchimpConnectionTool(),
            ListMailchimpAudiencesTool.TheName => new ListMailchimpAudiencesTool(),
            RegisterMailchimpWebhookTool.TheName => new RegisterMailchimpWebhookTool(),
            CreateMailchimpMergeFieldTool.TheName => new CreateMailchimpMergeFieldTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "Unknown tool."),
        };

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
        => AgentToolTestContext.InvokeAsync(Create(toolName), services, arguments);

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null, YesSqlSession session = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        services.AddSingleton(Service());
        services.AddSingleton(session ?? Mock.Of<YesSqlSession>());

        return services.BuildServiceProvider();
    }

    private MailchimpAdminService Service(bool configured = true, MailchimpTestContext context = null, string baseUrl = "https://shop.example.com")
    {
        var site = new Mock<ISite>();
        site.SetupGet(value => value.BaseUrl).Returns(baseUrl);

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var links = new TemplateLinkGenerator((name, values) => name == MailchimpConstants.WebhookRouteName
            ? $"/mailing-lists/mailchimp/webhooks/{values["listId"]}/{values["secret"]}"
            : null);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(new DateTime(2026, 12, 7, 9, 0, 0, DateTimeKind.Utc));

        return new MailchimpAdminService(
            new FixedMailchimpCredentials(configured ? FixedMailchimpCredentials.Us21 : null),
            (context ?? _mailchimp).Client,
            _lists.Object,
            new SiteUrlGenerator(siteService.Object, Mock.Of<IHttpContextAccessor>(), links),
            _dataProtection,
            clock.Object,
            NullLogger<MailchimpAdminService>.Instance);
    }
}
