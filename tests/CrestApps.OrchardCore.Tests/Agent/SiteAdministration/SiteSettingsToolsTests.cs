using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Security;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.A2A.Drivers;
using CrestApps.OrchardCore.AI.Agent.Settings;
using CrestApps.OrchardCore.AI.Chat.Drivers;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Settings;
using static CrestApps.OrchardCore.Tests.Agent.SiteAdministration.SiteAdministrationToolHarness;

namespace CrestApps.OrchardCore.Tests.Agent.SiteAdministration;

/// <summary>
/// The site settings tools replay a settings page through the real display manager and MVC model binding: the
/// editor view models are read when the editor is built, a change is merged over the values the editor was built
/// with and posted back through the driver, a driver's validation error stops the save and the reload, and a secret
/// is neither returned nor accepted.
/// </summary>
public sealed class SiteSettingsToolsTests
{
    private const string Section = "ISite.TestSettings";

    [Fact]
    public async Task GetSiteSettings_ReturnsTheEditorValuesAndSchema_WithoutTheSecret()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetSiteSettingsTool(), services, new() { ["groupId"] = GroupId });

        // Assert
        Assert.DoesNotContain(Canary, result);

        var json = AgentToolTestContext.ReadJson(result);
        var section = Assert.Single(json.GetProperty("sections").EnumerateArray());
        var values = section.GetProperty("values");

        Assert.Equal(Section, section.GetProperty("name").GetString());
        Assert.Equal("Contoso", values.GetProperty("Title").GetString());
        Assert.Equal(10, values.GetProperty("PageSize").GetInt32());
        Assert.True(values.GetProperty("ApiKey").GetProperty("hasValue").GetBoolean());
        Assert.True(section.GetProperty("schema").GetProperty("properties").GetProperty("ApiKey").GetProperty("readOnly").GetBoolean());
        Assert.Equal("integer", section.GetProperty("schema").GetProperty("properties").GetProperty("PageSize").GetProperty("type").GetString());
        Assert.True(json.GetProperty("canUpdate").GetBoolean());
    }

    [Fact]
    public async Task GetSiteSettings_WhenTheGroupHasNoEditor_SaysItWasNotFound()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetSiteSettingsTool(), services, new() { ["groupId"] = "missing" });

        // Assert
        Assert.StartsWith("No settings page 'missing' was found", result);
    }

    [Fact]
    public async Task UpdateSiteSettings_ChangesOneField_AndKeepsTheOthersAndTheSecret()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = GroupId,
            ["changes"] = JsonNode.Parse($$"""{ "{{Section}}": { "showBanner": true } }"""),
        });

        // Assert
        Assert.DoesNotContain(Canary, result);

        var json = AgentToolTestContext.ReadJson(result);
        var stored = harness.StoredSettings[nameof(TestSettings)];

        Assert.True(json.GetProperty("saved").GetBoolean());
        Assert.Equal(1, harness.SiteSaves);
        Assert.True(stored[nameof(TestSettings.ShowBanner)].GetValue<bool>());
        Assert.Equal("Contoso", stored[nameof(TestSettings.Title)].GetValue<string>());
        Assert.Equal(10, stored[nameof(TestSettings.PageSize)].GetValue<int>());
        Assert.Equal(Canary + "-api-key", stored[nameof(TestSettings.ApiKey)].GetValue<string>());
        Assert.Equal($"{Section}.ShowBanner", Assert.Single(json.GetProperty("changed").EnumerateArray()).GetString());
        harness.ShellReleaseManager.Verify(manager => manager.RequestRelease(), Times.Once());
        harness.ShellReleaseManager.Verify(manager => manager.SuspendReleaseRequest(), Times.Never());
    }

    [Fact]
    public async Task GetSiteSettings_ForAPageWhoseEditorDoesNotShowItsValues_ReadsThemFromTheSavedSettings()
    {
        // Arrange: as Orchard Core's Cultures page, the editor leaves SupportedCultures and DefaultCulture empty.
        var harness = new SiteAdministrationToolHarness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetSiteSettingsTool(), services, new() { ["groupId"] = CulturesGroupId });

        // Assert
        var section = Assert.Single(AgentToolTestContext.ReadJson(result).GetProperty("sections").EnumerateArray());
        var values = section.GetProperty("values");
        var schema = section.GetProperty("schema").GetProperty("properties").GetProperty("SupportedCultures");

        Assert.Equal(new[] { "en-US" }, values.GetProperty("SupportedCultures").EnumerateArray().Select(culture => culture.GetString()));
        Assert.Equal("en-US", values.GetProperty("DefaultCulture").GetString());
        Assert.Equal("array", schema.GetProperty("type").GetString());
        Assert.Contains("JSON text", schema.GetProperty("description").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateSiteSettings_GivenAListForAFieldStoredAsJsonText_PostsItAsJsonText_AndReadsTheSavedValuesBack()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = CulturesGroupId,
            ["changes"] = JsonNode.Parse("""{ "ISite.LocalizationSettings": { "SupportedCultures": ["en-US", "fr-FR"] } }"""),
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var stored = harness.StoredSettings[nameof(LocalizationSettings)];
        var values = Assert.Single(json.GetProperty("sections").EnumerateArray()).GetProperty("values");

        Assert.True(json.GetProperty("saved").GetBoolean());
        Assert.Equal(new[] { "en-US", "fr-FR" }, stored[nameof(LocalizationSettings.SupportedCultures)].AsArray().Select(culture => culture.GetValue<string>()));

        // The default culture wasn't given: the current one was posted back, not cleared.
        Assert.Equal("en-US", stored[nameof(LocalizationSettings.DefaultCulture)].GetValue<string>());
        Assert.Equal("ISite.LocalizationSettings.SupportedCultures", Assert.Single(json.GetProperty("changed").EnumerateArray()).GetString());
        Assert.Equal(new[] { "en-US", "fr-FR" }, values.GetProperty("SupportedCultures").EnumerateArray().Select(culture => culture.GetString()));
    }

    [Fact]
    public async Task UpdateSiteSettings_GivenTextThatIsNotAListForAFieldStoredAsJsonText_SavesNothing()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = CulturesGroupId,
            ["changes"] = JsonNode.Parse("""{ "ISite.LocalizationSettings": { "SupportedCultures": "en-US,fr-FR" } }"""),
        });

        // Assert
        Assert.StartsWith("Nothing was saved: ", result, StringComparison.Ordinal);
        Assert.Contains("takes a list", result, StringComparison.Ordinal);
        Assert.Equal(0, harness.SiteSaves);
    }

    /// <summary>
    /// Verifies that the chat never changes which agents the A2A host exposes.
    /// </summary>
    [Fact]
    public async Task UpdateSiteSettings_ForTheAgentsTheA2AHostExposes_SavesNothing()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness
        {
            Configure = services => services
                .AddSingleton(Mock.Of<IAIProfileManager>())
                .AddScoped<IDisplayDriver<ISite>, A2AHostSettingsDisplayDriver>(),
        };
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = AIConstants.AISettingsGroupId,
            ["changes"] = JsonNode.Parse("""{ "ISite.A2AHostSettings": { "ExposeAllAgents": true } }"""),
        });

        // Assert
        Assert.StartsWith("Nothing was saved:", result, StringComparison.Ordinal);
        Assert.Contains("A2AHostSettings", result, StringComparison.Ordinal);
        Assert.Equal(0, harness.SiteSaves);
    }

    /// <summary>
    /// Verifies that the chat never turns off what protects the assistant, on the page that also holds its ordinary settings.
    /// </summary>
    [Fact]
    public async Task UpdateSiteSettings_ForTheDefencesOfTheAssistant_SavesNothing()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness
        {
            Configure = services => services.AddScoped<IDisplayDriver<ISite>, PromptSecurityOptionsDisplayDriver>(),
        };
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = AIConstants.AISettingsGroupId,
            ["changes"] = JsonNode.Parse($$"""{ "ISite.{{nameof(PromptSecurityOptions)}}": { "{{nameof(PromptSecurityOptions.EnableInjectionDetection)}}": false } }"""),
        });

        // Assert
        Assert.StartsWith("Nothing was saved:", result, StringComparison.Ordinal);
        Assert.Contains(nameof(PromptSecurityOptions), result, StringComparison.Ordinal);
        Assert.Contains("are not changed from the chat", result, StringComparison.Ordinal);
        Assert.Equal(0, harness.SiteSaves);
    }

    /// <summary>
    /// Verifies that the settings of the applications people sign in with are refused, and unrelated ones are not.
    /// </summary>
    [Theory]
    [InlineData("ISite.GoogleAuthenticationSettings", true)]
    [InlineData("ISite.GitHubAuthenticationSettings", true)]
    [InlineData("ISite.AzureADSettings", true)]
    [InlineData("ISite.MicrosoftAccountSettings", true)]
    [InlineData("ISite.FacebookSettings", true)]
    [InlineData("ISite.FacebookLoginSettings", true)]
    [InlineData("ISite.TwitterSettings", true)]
    [InlineData("ISite.TwitterSigninSettings", true)]
    [InlineData("ISite.OpenIdClientSettings", true)]
    [InlineData("ISite.GoogleAnalyticsSettings", false)]
    [InlineData("ISite.FacebookPixelSettings", false)]
    [InlineData("ISite.AdminSettings", false)]
    public void IsDeniedSection_CoversTheSettingsPeopleSignInWith(string sectionName, bool isDenied)
    {
        Assert.Equal(isDenied, UpdateSiteSettingsTool.IsDeniedSection(sectionName));
    }

    /// <summary>
    /// Verifies that a security section nobody listed is refused by its name, on any page.
    /// </summary>
    [Fact]
    public async Task UpdateSiteSettings_ForASecuritySectionThatIsNotListed_SavesNothing()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness
        {
            Configure = services => services.AddScoped<IDisplayDriver<ISite>, NewSecuritySettingsDisplayDriver>(),
        };
        using var services = harness.Build();

        // Act
        var refused = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = GroupId,
            ["changes"] = JsonNode.Parse($$"""{ "ISite.{{nameof(NewSecuritySettings)}}": { "Enabled": false } }"""),
        });
        var savesOfTheRefusedCall = harness.SiteSaves;
        var saved = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = GroupId,
            ["changes"] = JsonNode.Parse($$"""{ "{{Section}}": { "ShowBanner": true } }"""),
        });

        // Assert
        Assert.Contains($"{nameof(NewSecuritySettings)} decide", refused, StringComparison.Ordinal);
        Assert.Equal(0, savesOfTheRefusedCall);
        Assert.True(AgentToolTestContext.ReadJson(saved).GetProperty("saved").GetBoolean());
        Assert.Equal(1, harness.SiteSaves);
    }

    /// <summary>
    /// Verifies that a change to who may use a tool, kept by a settings editor, is recorded when the chat saves the
    /// settings, in the scope of the call rather than the connection's, also when the page can't be read back after the
    /// save, and dropped when the save is refused.
    /// </summary>
    [Theory]
    [InlineData(5, false, 1)]
    [InlineData(5, true, 1)]
    [InlineData(0, false, 0)]
    public async Task UpdateSiteSettings_RecordsAnAccessChange_OnlyWhenItSaves(int pageSize, bool readingBackFails, int expected)
    {
        // Arrange
        var changes = new List<AIToolAccessChangeRecord>();
        var sink = new Mock<IAIToolAccessChangeSink>();
        sink.Setup(s => s.RecordAsync(It.IsAny<AIToolAccessChangeRecord>(), It.IsAny<CancellationToken>()))
            .Callback((AIToolAccessChangeRecord change, CancellationToken _) => changes.Add(change))
            .Returns(Task.CompletedTask);
        SiteAdministrationToolHarness harness = null;
        harness = new SiteAdministrationToolHarness
        {
            Configure = services => services
                .AddSingleton(sink.Object)
                .AddScoped<AIToolAccessChangeRecorder>()
                .AddScoped<IDisplayDriver<ISite>, AccessChangingDisplayDriver>()
                .AddScoped<IDisplayManager<ISite>>(provider => new FailingDisplayManager(
                    ActivatorUtilities.CreateInstance<DisplayManager<ISite>>(provider),
                    () => readingBackFails && harness.SiteSaves > 0)),
        };
        using var services = harness.Build();

        // The connection's own services hold a recorder that is never flushed.
        var connection = new Mock<IAIToolAccessChangeSink>(MockBehavior.Strict);
        using var connectionServices = new ServiceCollection()
            .AddLogging()
            .AddHttpContextAccessor()
            .AddSingleton(connection.Object)
            .AddScoped<AIToolAccessChangeRecorder>()
            .BuildServiceProvider();
        services.GetRequiredService<IHttpContextAccessor>().HttpContext.RequestServices = connectionServices;

        // Act
        await Record.ExceptionAsync(() => new ShellScope(new ShellContext { ServiceProvider = services }).UsingServiceScopeAsync(scope => AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), scope.ServiceProvider, new()
        {
            ["groupId"] = GroupId,
            ["changes"] = JsonNode.Parse($$"""{ "{{Section}}": { "PageSize": {{pageSize}} } }"""),
        })));

        // Assert
        Assert.Equal(expected, harness.SiteSaves);
        Assert.Equal(expected, changes.Count);
    }

    [Fact]
    public async Task UpdateSiteSettings_WhenTheDriverRejectsAValue_ReturnsItsErrorAndSavesNothing()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = GroupId,
            ["changes"] = JsonNode.Parse($$"""{ "{{Section}}": { "PageSize": 0 } }"""),
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var error = Assert.Single(json.GetProperty("errors").EnumerateArray());

        Assert.False(json.GetProperty("saved").GetBoolean());
        Assert.Equal($"{Section}.PageSize", error.GetProperty("field").GetString());
        Assert.Equal("The page size must be greater than zero.", error.GetProperty("message").GetString());
        Assert.Equal(0, harness.SiteSaves);
        harness.ShellReleaseManager.Verify(manager => manager.SuspendReleaseRequest(), Times.Once());
    }

    [Fact]
    public async Task UpdateSiteSettings_WhenARequiredValueIsCleared_ReturnsTheValidationErrorOfTheViewModel()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = GroupId,
            ["changes"] = JsonNode.Parse($$"""{ "{{Section}}": { "Title": "" } }"""),
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.False(json.GetProperty("saved").GetBoolean());
        Assert.Contains(json.GetProperty("errors").EnumerateArray(), error => error.GetProperty("field").GetString() == $"{Section}.Title");
        Assert.Equal(0, harness.SiteSaves);
    }

    [Theory]
    [InlineData("""{ "ISite.TestSettings": { "ApiKey": "new-key" } }""", "is a secret")]
    [InlineData("""{ "ISite.TestSettings": { "Colour": "red" } }""", "is not a field")]
    [InlineData("""{ "ISite.Other": { "Title": "x" } }""", "There is no section")]
    public async Task UpdateSiteSettings_WhenAChangeIsNotAllowed_SavesNothing(string changes, string expected)
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = GroupId,
            ["changes"] = JsonNode.Parse(changes),
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result);
        Assert.Contains(expected, result);
        Assert.Equal(0, harness.SiteSaves);
        harness.ShellReleaseManager.Verify(manager => manager.RequestRelease(), Times.Never());
    }

    [Fact]
    public async Task UpdateSiteSettings_ForACallerWhoHoldsNoPermission_SavesTheChangeWithoutAnyPermissionCheck()
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness
        {
            Authorize = (_, _) => false,
        };

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = GroupId,
            ["changes"] = JsonNode.Parse($$"""{ "{{Section}}": { "ShowBanner": true } }"""),
        });

        // Assert
        Assert.True(AgentToolTestContext.ReadJson(result).GetProperty("saved").GetBoolean());
        Assert.Equal(1, harness.SiteSaves);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Theory]
    [InlineData("Https")]
    [InlineData("userRegistration")]
    [InlineData("userLogin")]
    [InlineData("reverseproxy")]
    [InlineData("userResetPassword")]
    [InlineData("userChangeEmail")]
    [InlineData("recaptcha")]
    [InlineData("SecurityHeaders")]
    public async Task UpdateSiteSettings_ForASettingsPageThatCanLockPeopleOut_SavesNothing(string groupId)
    {
        // Arrange
        var harness = new SiteAdministrationToolHarness();

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateSiteSettingsTool(), services, new()
        {
            ["groupId"] = groupId,
            ["changes"] = JsonNode.Parse($$"""{ "{{Section}}": { "ShowBanner": true } }"""),
        });

        // Assert
        Assert.StartsWith("Nothing was saved: the '", result, StringComparison.Ordinal);
        Assert.Contains("are not changed from the chat", result, StringComparison.Ordinal);
        Assert.Equal(0, harness.SiteSaves);
    }

    /// <summary>
    /// The settings of a security feature the tool has never heard of.
    /// </summary>
    public class NewSecuritySettings
    {
        public bool Enabled { get; set; }
    }

    private sealed class NewSecuritySettingsDisplayDriver : SiteDisplayDriver<NewSecuritySettings>
    {
        protected override string SettingsGroupId => GroupId;

        public override IDisplayResult Edit(ISite site, NewSecuritySettings settings, BuildEditorContext context)
        {
            return Initialize<NewSecuritySettings>("NewSecuritySettings_Edit", model => model.Enabled = settings.Enabled)
                .Location("Content:2")
                .OnGroup(GroupId);
        }
    }

    // A settings editor on the test page that changes who may use a tool.
    private sealed class FailingDisplayManager : IDisplayManager<ISite>
    {
        private readonly IDisplayManager<ISite> _inner;
        private readonly Func<bool> _fails;

        public FailingDisplayManager(IDisplayManager<ISite> inner, Func<bool> fails)
        {
            _inner = inner;
            _fails = fails;
        }

        public Task<IShape> BuildDisplayAsync(ISite model, IUpdateModel updater, string displayType = "", string groupId = "")
            => _inner.BuildDisplayAsync(model, updater, displayType, groupId);

        public Task<IShape> BuildEditorAsync(ISite model, IUpdateModel updater, bool isNew, string groupId = "", string htmlPrefix = "")
            => _fails() ? throw new InvalidOperationException("The page could not be read.") : _inner.BuildEditorAsync(model, updater, isNew, groupId, htmlPrefix);

        public Task<IShape> UpdateEditorAsync(ISite model, IUpdateModel updater, bool isNew, string groupId = "", string htmlPrefix = "")
            => _inner.UpdateEditorAsync(model, updater, isNew, groupId, htmlPrefix);
    }

    private sealed class AccessChangingDisplayDriver : DisplayDriver<ISite>
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public AccessChangingDisplayDriver(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public override async Task<IDisplayResult> UpdateAsync(ISite site, UpdateEditorContext context)
        {
            await AIToolAccessSettingsChanges.RecordAsync(
                _httpContextAccessor,
                AIToolAccessSettingsChanges.SettingsResourceType,
                "test",
                "Test",
                AIToolAccessSettingsChanges.Build(("expose all", AIToolAccessSettingsChanges.ForSwitch(false))),
                AIToolAccessSettingsChanges.Build(("expose all", AIToolAccessSettingsChanges.ForSwitch(true))),
                context.Updater.ModelState);

            return null;
        }
    }
}
