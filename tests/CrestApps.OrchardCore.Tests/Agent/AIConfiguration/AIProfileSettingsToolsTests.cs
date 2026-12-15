using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Templates.Models;
using CrestApps.Core.Templates.Rendering;
using CrestApps.Core.Templates.Services;
using CrestApps.OrchardCore.AI.Agent.Profiles;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Tests.Agent.AIConfiguration;

/// <summary>
/// O1: the profile editor is read and changed section by section through its display drivers, as its admin page does;
/// the change is checked against the capability rules and never touches the running assistant. The capabilities tool
/// also sets MCP and A2A connections, and the prompt templates the editor's picker offers can be listed and selected.
/// </summary>
public sealed class AIProfileSettingsToolsTests
{
    [Fact]
    public async Task GetAIProfileSettings_ListsTheSections_ThenReadsTheValuesAndSchemaOfOne()
    {
        // Arrange
        var harness = CreateHarness();
        harness.AddProfile("support", "support", configure: profile => profile.Put(new TestGuardrails { Enabled = true, Topics = "politics", MaxTurns = 5 }));

        using var services = harness.Build();

        // Act
        var list = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new GetAIProfileSettingsTool(), services, new() { ["profileId"] = "support" }));
        var section = list.GetProperty("sections")[0].GetProperty("name").GetString();
        var detail = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new GetAIProfileSettingsTool(), services, new()
        {
            ["profileId"] = "support",
            ["sections"] = new[] { section },
        }));

        // Assert
        Assert.Contains("Topics", list.GetProperty("sections")[0].GetProperty("fields").EnumerateArray().Select(field => field.GetString()));
        var values = detail.GetProperty("sections")[0].GetProperty("values");
        Assert.Equal("politics", values.GetProperty("Topics").GetString());
        Assert.Equal(5, values.GetProperty("MaxTurns").GetInt32());
        Assert.True(detail.GetProperty("sections")[0].TryGetProperty("schema", out _));
    }

    [Fact]
    public async Task TheSettingsTools_RefuseACallerWithoutThePermission_OrNotSignedIn()
    {
        // Arrange
        var denied = CreateHarness();
        denied.Authorize = (permission, _) => permission.Name != AIPermissions.ManageAIProfiles.Name;
        denied.AddProfile("support", "support");
        var anonymous = CreateHarness();
        anonymous.SignedIn = false;
        anonymous.AddProfile("support", "support");

        using var deniedServices = denied.Build();
        using var anonymousServices = anonymous.Build();

        // Act
        var read = await AgentToolTestContext.InvokeAsync(new GetAIProfileSettingsTool(), deniedServices, new() { ["profileId"] = "support" });
        var write = await AgentToolTestContext.InvokeAsync(new UpdateAIProfileSettingsTool(), anonymousServices, new() { ["profileId"] = "support", ["changes"] = new Dictionary<string, object> { ["x"] = new Dictionary<string, object> { ["y"] = 1 } } });

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, read);
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, write);
        Assert.Empty(anonymous.Profiles.Updated);
    }

    [Fact]
    public async Task UpdateAIProfileSettings_ChangesOneField_KeepsTheOthers_AndSavesAVersionNote()
    {
        // Arrange
        var harness = CreateHarness();
        var stored = harness.AddProfile("support", "support", configure: profile => profile.Put(new TestGuardrails { Enabled = true, Topics = "politics", MaxTurns = 5 }));

        using var services = harness.Build();
        var section = await GetSectionAsync(services, "support");

        // Act
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new UpdateAIProfileSettingsTool(), services, new()
        {
            ["profileId"] = "support",
            ["changes"] = JsonElement.Parse($$$"""{"{{{section}}}":{"MaxTurns":9}}"""),
        }));

        // Assert: the stored profile is the one saved; saving a copy would store a second profile with its id.
        Assert.True(result.GetProperty("saved").GetBoolean());
        var saved = Assert.Single(harness.Profiles.Updated);
        Assert.Same(stored, saved);
        var guardrails = saved.GetOrCreate<TestGuardrails>();
        Assert.Equal(9, guardrails.MaxTurns);
        Assert.Equal("politics", guardrails.Topics);
        Assert.True(guardrails.Enabled);
        Assert.Contains(AgentToolTestContext.UserName, saved.GetOrCreate<AIProfileVersionMetadata>().PendingNote);
    }

    [Fact]
    public async Task UpdateAIProfileSettings_WhenTheDriverRejectsAValue_ReturnsItsErrorAndSavesNothing()
    {
        // Arrange
        var harness = CreateHarness();
        var profile = harness.AddProfile("support", "support", configure: profile => profile.Put(new TestGuardrails { Topics = "politics", MaxTurns = 5 }));

        using var services = harness.Build();
        var section = await GetSectionAsync(services, "support");

        // Act
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new UpdateAIProfileSettingsTool(), services, new()
        {
            ["profileId"] = "support",
            ["changes"] = JsonElement.Parse($$$"""{"{{{section}}}":{"MaxTurns":0}}"""),
        }));

        // Assert
        Assert.False(result.GetProperty("saved").GetBoolean());
        Assert.Contains("at least one turn", result.GetProperty("errors").GetRawText());
        Assert.Empty(harness.Profiles.Updated);
        Assert.Equal(5, profile.GetOrCreate<TestGuardrails>().MaxTurns);
    }

    [Fact]
    public async Task UpdateAIProfileSettings_RefusesTheRunningAssistant()
    {
        // Arrange
        var harness = CreateHarness();
        var profile = harness.AddProfile("admin-assistant", "admin-assistant", configure: profile => profile.Put(new TestGuardrails { Topics = "politics", MaxTurns = 5 }));

        using var services = harness.Build();
        var section = await GetSectionAsync(services, "admin-assistant");
        using var turn = AIConfigurationToolHarness.BeginTurn(profile);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateAIProfileSettingsTool(), services, new()
        {
            ["profileId"] = "admin-assistant",
            ["changes"] = JsonElement.Parse($$$"""{"{{{section}}}":{"MaxTurns":2}}"""),
        });

        // Assert
        Assert.StartsWith("Refused", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task UpdateAIProfileSettings_RefusesAnEditorChangeThatAddsAToolTheCallerMayNotUse()
    {
        // Arrange: the test editor also selects one tool, as the tools card does.
        var harness = CreateHarness();
        harness.DeniedTools.Add(AIConfigurationToolHarness.PowerfulToolName);
        var profile = harness.AddProfile("support", "support", configure: profile => profile.Put(new TestGuardrails { Topics = "politics", MaxTurns = 5 }));

        using var services = harness.Build();
        var section = await GetSectionAsync(services, "support");

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateAIProfileSettingsTool(), services, new()
        {
            ["profileId"] = "support",
            ["changes"] = JsonElement.Parse($$$"""{"{{{section}}}":{"Tool":"{{{AIConfigurationToolHarness.PowerfulToolName}}}"}}"""),
        });

        // Assert
        Assert.StartsWith("Nothing was changed", result);
        Assert.Empty(harness.Profiles.Updated);
        Assert.False(profile.TryGet<FunctionInvocationMetadata>(out _));
    }

    [Fact]
    public async Task UpdateAIProfileSettings_RefusesASectionTheEditorDoesNotHave()
    {
        // Arrange
        var harness = CreateHarness();
        harness.AddProfile("support", "support");

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new UpdateAIProfileSettingsTool(), services, new()
        {
            ["profileId"] = "support",
            ["changes"] = JsonElement.Parse("""{"Nope":{"MaxTurns":2}}"""),
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result);
        Assert.Empty(harness.Profiles.Updated);
    }

    [Fact]
    public async Task SetAIProfileCapabilities_SetsTheMcpConnections_AndRefusesAnUnknownOne()
    {
        // Arrange
        var harness = CreateHarness();
        var profile = harness.AddProfile("support", "support");
        var connections = new Mock<ISourceCatalogManager<McpConnection>>();
        connections.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult<IEnumerable<McpConnection>>([new McpConnection { ItemId = "mcp-1" }]));
        harness.Configure += services => services.AddSingleton(connections.Object);

        using var services = harness.Build();

        // Act
        var unknown = await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "support", ["mcpConnectionIds"] = new[] { "ghost" } });
        var known = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SetAIProfileCapabilitiesTool(), services, new() { ["profileId"] = "support", ["mcpConnectionIds"] = new[] { "mcp-1" } }));

        // Assert
        Assert.StartsWith("Nothing was changed", unknown);
        Assert.Equal("mcp-1", known.GetProperty("mcpConnectionIds")[0].GetString());
        Assert.Equal(["mcp-1"], profile.GetOrCreate<AIProfileMcpMetadata>().ConnectionIds);
    }

    [Fact]
    public async Task ListAIPromptTemplates_ListsTheListableTemplates_WithTheirParameters()
    {
        // Arrange
        var harness = CreateHarness();

        using var services = harness.Build();

        // Act
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ListAIPromptTemplatesTool(), services, new() { ["category"] = "Tone" }));

        // Assert
        var template = Assert.Single(result.GetProperty("templates").EnumerateArray());
        Assert.Equal("friendly-tone", template.GetProperty("id").GetString());
        Assert.Equal("audience", template.GetProperty("parameters")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task SaveAIProfile_SelectsATemplateAModuleShips_AndRefusesAHiddenOne()
    {
        // Arrange
        var harness = CreateHarness();
        harness.AddProfile("support", "support");

        using var services = harness.Build();

        // Act
        var shipped = await AgentToolTestContext.InvokeAsync(new SaveAIProfileTool(), services, new() { ["profileId"] = "support", ["promptTemplateIds"] = new[] { "friendly-tone" } });
        var hidden = await AgentToolTestContext.InvokeAsync(new SaveAIProfileTool(), services, new() { ["profileId"] = "support", ["promptTemplateIds"] = new[] { "hidden-rules" } });

        // Assert
        Assert.DoesNotContain("Nothing was saved", shipped);
        Assert.Contains("friendly-tone", harness.Profiles.Find("support").GetOrCreate<PromptTemplateMetadata>().Templates.Select(selection => selection.TemplateId));
        Assert.StartsWith("Nothing was saved", hidden);
    }

    private static async Task<string> GetSectionAsync(IServiceProvider services, string profileId)
    {
        var list = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new GetAIProfileSettingsTool(), services, new() { ["profileId"] = profileId }));

        return list.GetProperty("sections")[0].GetProperty("name").GetString();
    }

    private static AIConfigurationToolHarness CreateHarness()
    {
        var templates = new Mock<ITemplateService>();
        templates.Setup(service => service.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new Template
            {
                Id = "friendly-tone",
                Source = "module",
                Metadata = new TemplateMetadata { Title = "Friendly tone", Category = "Tone", Parameters = [new TemplateParameterDescriptor { Name = "audience", Description = "Who reads it." }] },
            },
            new Template { Id = "hidden-rules", Metadata = new TemplateMetadata { Title = "Hidden", Category = "Tone", IsListable = false } },
            new Template { Id = "safety", Metadata = new TemplateMetadata { Title = "Safety", Category = "Safety" } },
        ]);
        templates.Setup(service => service.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => id switch
            {
                "friendly-tone" => new Template { Id = "friendly-tone", Metadata = new TemplateMetadata { Title = "Friendly tone" } },
                "hidden-rules" => new Template { Id = "hidden-rules", Metadata = new TemplateMetadata { IsListable = false } },
                _ => null,
            });

        return new AIConfigurationToolHarness
        {
            Configure = services =>
            {
                services.AddLocalization();
                services.AddMvcCore().AddDataAnnotations();
                services.AddEditorDisplayManagement();
                services.AddScoped<IDisplayDriver<AIProfile>, TestGuardrailsDriver>();
                services.AddSingleton(templates.Object);
                services.AddSingleton(Mock.Of<ITemplateEngine>());
                services.AddScoped<PromptTemplateSelectionService>();
            },
        };
    }

    public sealed class TestGuardrails
    {
        public bool Enabled { get; set; }

        public string Topics { get; set; }

        public int MaxTurns { get; set; }
    }

    /// <summary>
    /// A profile driver written the way the AI features' are: it binds its view model with its prefix, validates and
    /// writes to the profile's metadata; it also selects one tool, as the tools card does.
    /// </summary>
    public sealed class TestGuardrailsDriver : DisplayDriver<AIProfile>
    {
        public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
            => Initialize<TestGuardrailsViewModel>("TestGuardrails_Edit", model =>
            {
                var settings = profile.GetOrCreate<TestGuardrails>();
                model.Enabled = settings.Enabled;
                model.Topics = settings.Topics;
                model.MaxTurns = settings.MaxTurns;
                model.Tool = profile.TryGet<FunctionInvocationMetadata>(out var tools) ? tools.Names?.FirstOrDefault() : null;
            }).Location("Content:1");

        public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
        {
            var model = new TestGuardrailsViewModel();

            await context.Updater.TryUpdateModelAsync(model, Prefix);

            if (model.MaxTurns < 1)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaxTurns), "Allow at least one turn.");
            }

            profile.Put(new TestGuardrails { Enabled = model.Enabled, Topics = model.Topics, MaxTurns = model.MaxTurns });

            if (!string.IsNullOrEmpty(model.Tool))
            {
                profile.Put(new FunctionInvocationMetadata { Names = [model.Tool] });
            }

            return Edit(profile, context);
        }
    }
}

public class TestGuardrailsViewModel
{
    public bool Enabled { get; set; }

    public string Topics { get; set; }

    [Range(0, 100)]
    public int MaxTurns { get; set; }

    public string Tool { get; set; }
}
