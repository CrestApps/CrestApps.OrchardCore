using System.Linq.Expressions;
using System.Reflection;
using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Services;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Entities;
using OrchardCore.Environment.Options;
using OrchardCore.Secrets;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Mcp;

/// <summary>
/// What the MCP server settings save. Exposing every tool hands MCP clients tools the editor may not pick, so only a
/// user who may pick every tool can turn it on; the tool list changes only the tools the editor may pick.
/// </summary>
public sealed class McpServerSettingsDisplayDriverTests
{
    private const string _strongKey = "k9fJ2mQ8xT4vB7nR1cW6yL3pZ5hD0sGa";

    [Fact]
    public async Task UpdateAsync_WithoutAccessToEveryTool_IgnoresExposeAllTools()
    {
        // Arrange
        var settings = new McpServerSettings { ExposeAllTools = false };
        var driver = CreateDriver(pickable: ["lookup"], McpServerPermissionsProvider.ManageMcpServerSettings);

        // Act
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, Post(exposeAllTools: true));

        // Assert
        Assert.False(settings.ExposeAllTools);
    }

    [Fact]
    public async Task UpdateAsync_WithAccessToEveryTool_SavesExposeAllTools()
    {
        // Arrange
        var settings = new McpServerSettings { ExposeAllTools = false };
        var driver = CreateDriver(pickable: ["lookup"], McpServerPermissionsProvider.ManageMcpServerSettings, AIPermissions.AccessAnyAITool);

        // Act
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, Post(exposeAllTools: true));

        // Assert
        Assert.True(settings.ExposeAllTools);
    }

    [Fact]
    public async Task UpdateAsync_KeepsToolsTheEditorMayNotPick_AndIgnoresForgedOnes()
    {
        // Arrange
        var settings = new McpServerSettings { Tools = ["wire", "lookup"] };
        var driver = CreateDriver(pickable: ["lookup", "notes"], McpServerPermissionsProvider.ManageMcpServerSettings);

        // Act: the editor unticks lookup, ticks notes, and a forged post adds secret.
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, Post(exposeAllTools: false, "notes", "secret"));

        // Assert
        Assert.Equal(["wire", "notes"], settings.Tools);
    }

    [Fact]
    public async Task UpdateAsync_RemovesASavedToolThatNeedsAnApproval_ButNeverAddsOne()
    {
        // Arrange: MCP clients can't give an approval, so the page doesn't offer the tool, but it is saved.
        var settings = new McpServerSettings { Tools = ["refund", "lookup"] };
        var driver = CreateDriver(pickable: ["lookup", "refund"], McpServerPermissionsProvider.ManageMcpServerSettings);

        // Act
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, Post(exposeAllTools: false, "refund", "lookup"));
        var kept = settings.Tools;
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, Post(exposeAllTools: false, "lookup"));
        var removed = settings.Tools;
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, Post(exposeAllTools: false, "refund", "lookup"));

        // Assert
        Assert.Equal(["lookup", "refund"], kept.Order());
        Assert.Equal(["lookup"], removed);
        Assert.Equal(["lookup"], settings.Tools);
    }

    [Fact]
    public async Task UpdateAsync_KeepsASavedToolThatNeedsAnApproval_WhenTheEditorMayNotPickIt()
    {
        // Arrange
        var settings = new McpServerSettings { Tools = ["refund", "lookup"] };
        var driver = CreateDriver(pickable: ["lookup"], McpServerPermissionsProvider.ManageMcpServerSettings);

        // Act
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, Post(exposeAllTools: false));

        // Assert
        Assert.Equal(["refund"], settings.Tools);
    }

    [Fact]
    public async Task UpdateAsync_RefusesAnEnteredKeyShorterThan32Characters()
    {
        // Arrange
        var settings = new McpServerSettings { ApiKeyHash = AIApiKeys.Hash(_strongKey) };
        var driver = CreateDriver(pickable: [], McpServerPermissionsProvider.ManageMcpServerSettings);
        var context = PostWithKey(exposeAllTools: false, apiKey: "too-short-key");

        // Act
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.Equal(AIApiKeys.Hash(_strongKey), settings.ApiKeyHash);
    }

    [Fact]
    public async Task UpdateAsync_KeepsOnlyTheHashOfALongEnoughKey()
    {
        // Arrange
        var settings = new McpServerSettings();
        var driver = CreateDriver(pickable: [], McpServerPermissionsProvider.ManageMcpServerSettings);
        var context = PostWithKey(exposeAllTools: false, apiKey: " " + _strongKey + " ");

        // Act
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(AIApiKeys.Hash(_strongKey), settings.ApiKeyHash);
        Assert.Null(settings.ApiKey);
    }

    [Theory]
    [InlineData("Support", false)]
    [InlineData("", true)]
    public async Task ReplacingTheKey_UnderARoleTheEditorMayNotChoose_IsRefused_UnlessTheKeyStepsDownToTheVisitor(string postedRole, bool valid)
    {
        // Arrange: someone with more access mapped the key to Support; the editor may manage the MCP server settings,
        // but does not hold every permission of Support.
        var settings = new McpServerSettings { AuthenticationType = McpServerAuthenticationType.OpenId, KeyRoleName = "Support" };
        McpServerApiKeys.SetKey(settings, "an-older-key-that-someone-else-set-0001");
        var identityServices = CrestApps.OrchardCore.Tests.AI.ServiceIdentity.AIServiceIdentityTests.CreateServices();
        var snapshots = new AIServiceIdentityWorkSnapshots();
        var driver = CreateDriver(pickable: [], snapshots, McpServerPermissionsProvider.ManageMcpServerSettings);
        var keyDriver = new McpServerKeyIdentityDisplayDriver(
            identityServices.GetRequiredService<AIServiceIdentityRoles>(),
            snapshots,
            TestSecurity.Granting(McpServerPermissionsProvider.ManageMcpServerSettings),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = CrestApps.OrchardCore.Tests.AI.ServiceIdentity.AIServiceIdentityTests.Editor() } },
            Mock.Of<IOptionsUpdateNotifier>(),
            new PassThroughStringLocalizer<McpServerKeyIdentityDisplayDriver>());
        var context = PostWithKey(exposeAllTools: false, apiKey: _strongKey, roleName: postedRole);

        var site = new SiteSettings();
        site.Put(settings);

        // Act: the page gives each driver its own copy of the settings.
        await driver.UpdateAsync(site, context);
        await keyDriver.UpdateAsync(site, context);

        // Assert: nothing is saved when the page has an error.
        Assert.Equal(valid, context.Updater.ModelState.IsValid);
        Assert.Equal(valid ? null : "Support", site.GetOrCreate<McpServerSettings>().KeyRoleName);
    }

    /// <summary>
    /// Verifies that a server that has no audience for its OpenID tokens yet, as after an upgrade, doesn't keep the other
    /// AI settings on the page from being saved, and that a change that leaves it without one is refused.
    /// </summary>
    [Theory]
    [InlineData(McpServerAuthenticationType.OpenId, null, null, true)]
    [InlineData(McpServerAuthenticationType.OpenId, "api://mcp", "api://mcp", true)]
    [InlineData(McpServerAuthenticationType.OpenId, null, "api://mcp", true)]
    [InlineData(McpServerAuthenticationType.OpenId, "api://mcp", null, false)]
    [InlineData(McpServerAuthenticationType.ApiKey, null, null, false)]
    [InlineData(McpServerAuthenticationType.ApiKey, null, "api://mcp", true)]
    public async Task SavingThePageWithOpenId_IsRefusedOnlyWhenAChangeLeavesNoAudience(McpServerAuthenticationType stored, string storedAudience, string postedAudience, bool valid)
    {
        // Arrange
        var site = new SiteSettings();
        site.Put(new McpServerSettings { AuthenticationType = stored, OpenIdAudience = storedAudience });
        var snapshots = new AIServiceIdentityWorkSnapshots();
        var driver = CreateDriver(pickable: [], snapshots, McpServerPermissionsProvider.ManageMcpServerSettings);
        var hostDriver = CreateHostDriver(snapshots, McpServerPermissionsProvider.ManageMcpServerSettings);
        var context = CreateContext(new PostedMcpServerSettings { AuthenticationType = McpServerAuthenticationType.OpenId, OpenIdAudience = postedAudience });

        // Act
        await driver.UpdateAsync(site, context);
        await hostDriver.UpdateAsync(site, context);

        // Assert
        Assert.Equal(valid, context.Updater.ModelState.IsValid);
        Assert.Equal(valid ? postedAudience : storedAudience, site.GetOrCreate<McpServerSettings>().OpenIdAudience);
    }

    /// <summary>
    /// Verifies that exposing every prompt or resource, including ones added later, is changed only by a user who may pick
    /// every AI tool: for anyone else who manages the MCP server, the saved switches stay as they were, on or off.
    /// </summary>
    [Theory]
    [InlineData(false, false, true, false)]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, false, false)]
    public async Task HostUpdateAsync_ExposeAllPromptsAndResources_ChangeOnlyForAUserWhoMayPickEveryTool(bool mayPickAll, bool stored, bool posted, bool expected)
    {
        // Arrange
        var settings = new McpServerSettings { AuthenticationType = McpServerAuthenticationType.ApiKey, ExposeAllPrompts = stored, ExposeAllResources = stored };
        Permission[] grants = mayPickAll
            ? [McpServerPermissionsProvider.ManageMcpServerSettings, AIPermissions.AccessAnyAITool]
            : [McpServerPermissionsProvider.ManageMcpServerSettings];
        var driver = CreateHostDriver(new AIServiceIdentityWorkSnapshots(), grants);
        var context = new UpdateEditorContext(
            Mock.Of<IShape>(),
            groupId: string.Empty,
            isNew: false,
            htmlFieldPrefix: string.Empty,
            Mock.Of<IShapeFactory>(),
            layout: null,
            new SameNamedFieldsUpdateModel(new PostedHostSettings { ExposeAllPrompts = posted, ExposeAllResources = posted }));

        // Act
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, context);

        // Assert
        Assert.Equal(expected, settings.ExposeAllPrompts);
        Assert.Equal(expected, settings.ExposeAllResources);
    }

    // A key anyone may try has to be strong, also when it is kept in a secret.
    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef", true, true)]
    [InlineData("short", true, false)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef", false, false)]
    public async Task ASecretChosenForTheKey_ReplacesTheHash_WhenItIsStrongAndTheUserMayViewSecrets(string value, bool canViewSecrets, bool isSaved)
    {
        // Arrange
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync("Mcp.Key", new TextSecret { Text = value });
        var hash = AIApiKeys.Hash(_strongKey);
        var settings = new McpServerSettings { ApiKeyHash = hash, AuthenticationType = McpServerAuthenticationType.ApiKey };
        var driver = CreateDriver([], snapshots: null, SecretServices.Create(new EphemeralDataProtectionProvider(), secrets, canViewSecrets), McpServerPermissionsProvider.ManageMcpServerSettings);
        var context = CreateContext(new PostedMcpServerSettings
        {
            AuthenticationType = McpServerAuthenticationType.ApiKey,
            ApiKey = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "Mcp.Key" },
        });

        // Act
        await driver.UpdateAsync(Mock.Of<ISite>(), settings, context);

        // Assert
        Assert.Equal(isSaved, context.Updater.ModelState.IsValid);
        Assert.Equal(isSaved ? "Mcp.Key" : null, settings.ApiKeySecretName);
        Assert.Equal(isSaved ? null : hash, settings.ApiKeyHash);
    }

    private sealed class PostedHostSettings
    {
        public bool ExposeAllPrompts { get; set; }

        public bool ExposeAllResources { get; set; }
    }

    private static McpServerHostSettingsDisplayDriver CreateHostDriver(AIServiceIdentityWorkSnapshots snapshots, params Permission[] grants)
        => new(
            new ServiceCollection().BuildServiceProvider(),
            snapshots,
            TestSecurity.Granting(grants),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana") } },
            Mock.Of<IOptionsUpdateNotifier>(),
            new PassThroughStringLocalizer<McpServerHostSettingsDisplayDriver>());

    private static McpServerSettingsDisplayDriver CreateDriver(string[] pickable, params Permission[] grants)
        => CreateDriver(pickable, snapshots: null, grants);

    private static McpServerSettingsDisplayDriver CreateDriver(string[] pickable, AIServiceIdentityWorkSnapshots snapshots, params Permission[] grants)
        => CreateDriver(pickable, snapshots, SecretServices.Create(new EphemeralDataProtectionProvider()), grants);

    private static McpServerSettingsDisplayDriver CreateDriver(string[] pickable, AIServiceIdentityWorkSnapshots snapshots, IServiceProvider secretServices, params Permission[] grants)
    {
        var services = new ServiceCollection();

        services.AddCoreAITool<LookupTool>("lookup").WithTitle("Lookup").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<NotesTool>("notes").WithTitle("Notes").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<WireTool>("wire").WithTitle("Wire").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<SecretTool>("secret").WithTitle("Secret").AsRead().AnonymousSafe().Selectable();

        services.AddCoreAITool<RefundTool>("refund").WithTitle("Refund").AsWrite().RequireApproval().Selectable();

        var provider = services.BuildServiceProvider();

        var evaluator = new Mock<IAIToolAccessEvaluator>();
        evaluator
            .Setup(service => service.IsAuthorizedAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>()))
            .ReturnsAsync((ClaimsPrincipal _, string name) => pickable.Contains(name, StringComparer.OrdinalIgnoreCase));

        var instances = new Mock<IAIToolInstanceAccessor>();
        instances.Setup(accessor => accessor.GetAccessibleInstancesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);

        return new McpServerSettingsDisplayDriver(
            provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>(),
            instances.Object,
            TestSecurity.Granting(grants),
            evaluator.Object,
            // The current request is one for the whole test, so the services that check View secrets belong to this one too.
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { RequestServices = secretServices, User = TestSecurity.User("ana") } },
            Mock.Of<IOptionsUpdateNotifier>(),
            secretServices,
            new PassThroughStringLocalizer<McpServerSettingsDisplayDriver>(),
            snapshots);
    }

    private static UpdateEditorContext Post(bool exposeAllTools, params string[] ticked)
        => PostWithKey(exposeAllTools, apiKey: null, ticked);

    private static UpdateEditorContext PostWithKey(bool exposeAllTools, string apiKey, params string[] ticked)
        => PostWithKey(exposeAllTools, apiKey, roleName: null, ticked);

    private static UpdateEditorContext PostWithKey(bool exposeAllTools, string apiKey, string roleName, params string[] ticked)
        => CreateContext(new PostedMcpServerSettings
        {
            AuthenticationType = apiKey is null ? McpServerAuthenticationType.OpenId : McpServerAuthenticationType.ApiKey,
            ExposeAllTools = exposeAllTools,
            ApiKey = new SecretInputViewModel { Value = apiKey },
            RoleName = roleName,
            SelectedToolNames = ticked,
        });

    private static UpdateEditorContext CreateContext(PostedMcpServerSettings posted)
        => new(
            Mock.Of<IShape>(),
            groupId: AIConstants.AISettingsGroupId,
            isNew: false,
            htmlFieldPrefix: string.Empty,
            Mock.Of<IShapeFactory>(),
            layout: null,
            new SameNamedFieldsUpdateModel(posted));

    // The settings page posts the fields of the authentication card, the exposed tools card and the tool picker in one form.
    private sealed class PostedMcpServerSettings
    {
        public McpServerAuthenticationType AuthenticationType { get; set; }

        public bool ExposeAllTools { get; set; }

        public SecretInputViewModel ApiKey { get; set; }

        public string RoleName { get; set; }

        public string OpenIdAudience { get; set; }

        public string[] SelectedToolNames { get; set; }
    }

    // Binds every model a driver asks for from the posted fields of the same name, as one form posts the fields of all
    // the cards on the page.
    private sealed class SameNamedFieldsUpdateModel : IUpdateModel
    {
        private readonly object _posted;

        public SameNamedFieldsUpdateModel(object posted)
        {
            _posted = posted;
        }

        public ModelStateDictionary ModelState { get; } = new();

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model)
            where TModel : class
            => TryUpdateModelAsync(model, string.Empty);

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix)
            where TModel : class
        {
            foreach (var property in typeof(TModel).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var posted = _posted.GetType().GetProperty(property.Name);

                if (property.CanWrite && posted is not null && property.PropertyType.IsAssignableFrom(posted.PropertyType))
                {
                    property.SetValue(model, posted.GetValue(_posted));
                }
            }

            return Task.FromResult(true);
        }

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix, params Expression<Func<TModel, object>>[] includeExpressions)
            where TModel : class
            => TryUpdateModelAsync(model, prefix);

        public bool TryValidateModel(object model)
            => true;

        public bool TryValidateModel(object model, string prefix)
            => true;
    }

    private abstract class StubTool : AIFunction
    {
        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>(null);
    }

    private sealed class LookupTool : StubTool;

    private sealed class NotesTool : StubTool;

    private sealed class WireTool : StubTool;

    private sealed class SecretTool : StubTool;

    private sealed class RefundTool : StubTool;
}
