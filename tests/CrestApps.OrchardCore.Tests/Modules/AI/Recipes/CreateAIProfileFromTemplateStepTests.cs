using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// Round 5 (SEC-A3 follow-up): the <c>CreateAIProfileFromTemplate</c> step wrote a profile (new or existing) through the
/// manager's update before it validated it, so an invalid profile was saved anyway, and it never saved what the template
/// handlers changed on an existing profile. The template and the overrides are now applied to a copy, which is validated
/// and finished by the handlers before the profile is written once.
/// </summary>
public sealed class CreateAIProfileFromTemplateStepTests
{
    [Fact]
    public async Task AnInvalidUpdateOfAnExistingProfile_IsNotWritten()
    {
        // Arrange
        var existing = new AIProfile { ItemId = "p1", Name = "support", DisplayText = "Before" };
        var manager = Manager(existing, valid: false);
        var context = Context(new JsonObject { ["TemplateId"] = "template", ["Name"] = "support", ["DisplayText"] = "After" });

        // Act
        await ExecuteAsync(Step(manager.Object, []), context);

        // Assert
        Assert.Contains("The profile isn't valid.", context.Errors);
        Assert.Equal("Before", existing.DisplayText);
        manager.Verify(m => m.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnInvalidNewProfile_IsNotWritten()
    {
        // Arrange
        var manager = Manager(existing: null, valid: false);
        var context = Context(new JsonObject { ["TemplateId"] = "template", ["Name"] = "support" });

        // Act
        await ExecuteAsync(Step(manager.Object, []), context);

        // Assert
        Assert.Contains("The profile isn't valid.", context.Errors);
        manager.Verify(m => m.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
        manager.Verify(m => m.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnExistingProfile_IsSavedOnce_WithTheOverridesAndWhatTheTemplateHandlersChanged()
    {
        // Arrange
        var existing = new AIProfile { ItemId = "p1", Name = "support", DisplayText = "Before" };
        var manager = Manager(existing, valid: true);
        var saved = new List<(string DisplayText, bool Applied)>();
        manager.Setup(m => m.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Callback((AIProfile profile, JsonNode _, CancellationToken _) => saved.Add((profile.DisplayText, profile.TryGet<AppliedMarker>(out var marker) && marker.Applied)))
            .Returns(ValueTask.CompletedTask);
        var context = Context(new JsonObject { ["TemplateId"] = "template", ["Name"] = "support", ["DisplayText"] = "After" });

        // Act
        await ExecuteAsync(Step(manager.Object, [new MarkingHandler()]), context);

        // Assert
        Assert.Empty(context.Errors);
        var write = Assert.Single(saved);
        Assert.Equal("After", write.DisplayText);
        Assert.True(write.Applied);
        Assert.False(existing.GetOrCreate<AppliedMarker>().IsNew);
        Assert.Same(existing, Assert.Single(manager.Invocations, invocation => invocation.Method.Name == nameof(IAIProfileManager.UpdateAsync)).Arguments[0]);
        manager.Verify(m => m.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnExistingProfile_KeepsTheOverridesOfItsConnectionOwnerAuthorAndCreationDate()
    {
        // Arrange
#pragma warning disable CS0618 // Type or member is obsolete - an older profile, and a recipe exported from it, still name a connection.
        var existing = new AIProfile { ItemId = "p1", Name = "support", ConnectionName = "old", OwnerId = "owner-old", Author = "old", CreatedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
        var manager = Manager(existing, valid: true);
        var context = Context(new JsonObject
        {
            ["TemplateId"] = "template",
            ["Name"] = "support",
            ["ConnectionName"] = "new",
            ["OwnerId"] = "owner-new",
            ["Author"] = "new",
            ["CreatedUtc"] = "2026-06-01T08:30:00Z",
        });
        await using var services = ProfileHandlers();

        // Act: in the tenant's scope, where the profile's own handler applies the overrides, as on a site.
        await new ShellScope(new ShellContext { ServiceProvider = services }).UsingServiceScopeAsync(_ => ExecuteAsync(Step(manager.Object, []), context));

        // Assert
        Assert.Empty(context.Errors);
        Assert.Equal(("new", "owner-new", "new"), (existing.ConnectionName, existing.OwnerId, existing.Author));
        Assert.Equal(new DateTime(2026, 6, 1, 8, 30, 0, DateTimeKind.Utc), existing.CreatedUtc);
    }

    [Fact]
    public async Task AnExistingProfile_KeepsItsConnectionOwnerAuthorAndCreationDate_WhenTheRecipeNamesNone()
    {
        // Arrange
        var created = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var existing = new AIProfile { ItemId = "p1", Name = "support", ConnectionName = "old", OwnerId = "owner-old", Author = "old", CreatedUtc = created };
        var manager = Manager(existing, valid: true);

        // Act
        await ExecuteAsync(Step(manager.Object, []), Context(new JsonObject { ["TemplateId"] = "template", ["Name"] = "support" }));

        // Assert
        Assert.Equal(("old", "owner-old", "old", created), (existing.ConnectionName, existing.OwnerId, existing.Author, existing.CreatedUtc));
#pragma warning restore CS0618
    }

    [Fact]
    public async Task ANewProfile_IsCreatedOnce_WithTheOverridesAndWhatTheTemplateHandlersChanged()
    {
        // Arrange
        var manager = Manager(existing: null, valid: true);
        AIProfile created = null;
        manager.Setup(m => m.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()))
            .Callback((AIProfile profile, CancellationToken _) => created = profile)
            .Returns(ValueTask.CompletedTask);
        var context = Context(new JsonObject { ["TemplateId"] = "template", ["ItemId"] = "4kzp7a3hgp0vctxsd8cwnygq9e", ["Name"] = "support", ["DisplayText"] = "New" });

        // Act
        await ExecuteAsync(Step(manager.Object, [new MarkingHandler()]), context);

        // Assert
        Assert.Empty(context.Errors);
        Assert.NotNull(created);
        Assert.Equal("4kzp7a3hgp0vctxsd8cwnygq9e", created.ItemId);
        Assert.Equal("New", created.DisplayText);
        Assert.True(created.TryGet<AppliedMarker>(out var marker) && marker.Applied);
        Assert.True(marker.IsNew);
        manager.Verify(m => m.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task TheToolsAndAgentsOfAFeatureThatIsOff_AreLeftOut_AndTheOnesTheRecipeNamesStay()
    {
        // Arrange: "orders-agent" and "searchContent" are on, "crm-agent" and "listLeads" are off.
        var manager = Manager(existing: null, valid: true);
        AIProfile created = null;
        manager.Setup(m => m.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AIProfile { Name = "orders-agent", Type = AIProfileType.Agent }]);
        manager.Setup(m => m.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()))
            .Callback((AIProfile profile, CancellationToken _) => created = profile)
            .Returns(ValueTask.CompletedTask);
        var fromTemplate = Context(new JsonObject { ["TemplateId"] = "template", ["Name"] = "office" });
        var named = Context(new JsonObject
        {
            ["TemplateId"] = "template",
            ["Name"] = "office",
            ["Properties"] = new JsonObject
            {
                [nameof(AgentInvocationMetadata)] = new JsonObject { ["Names"] = new JsonArray("orders-agent", "crm-agent") },
            },
        });

        // Act
        await ExecuteAsync(Step(manager.Object, [], OfficeTemplate()), fromTemplate);
        var office = created;
        await ExecuteAsync(Step(manager.Object, [], OfficeTemplate()), named);

        // Assert
        Assert.Empty(fromTemplate.Errors);
        Assert.Equal(["orders-agent"], office.GetOrCreate<AgentInvocationMetadata>().Names);
        Assert.Equal(["searchContent"], office.GetOrCreate<FunctionInvocationMetadata>().Names);

        Assert.Empty(named.Errors);
        Assert.Equal(["orders-agent", "crm-agent"], created.GetOrCreate<AgentInvocationMetadata>().Names);
    }

    [Fact]
    public async Task AnAgentAStoredProfileAlreadyHas_StaysWhileItsFeatureIsOff()
    {
        // Arrange: someone gave the profile "crm-agent" before its feature was turned off; the template names it too.
        var existing = new AIProfile { ItemId = "p1", Name = "support" };
        existing.Put(new AgentInvocationMetadata { Names = ["crm-agent"] });
        var manager = Manager(existing, valid: true);
        manager.Setup(m => m.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new AIProfile { Name = "orders-agent", Type = AIProfileType.Agent }]);
        var context = Context(new JsonObject { ["TemplateId"] = "template", ["Name"] = "support" });

        // Act
        await ExecuteAsync(Step(manager.Object, [], OfficeTemplate()), context);

        // Assert
        Assert.Empty(context.Errors);
        Assert.Equal(["orders-agent", "crm-agent"], existing.GetOrCreate<AgentInvocationMetadata>().Names);
    }

    private static AIProfileTemplate OfficeTemplate()
    {
        var template = new AIProfileTemplate { ItemId = "template", Name = "template", Source = AITemplateSources.Profile };
        template.Put(new ProfileTemplateMetadata
        {
            ProfileType = AIProfileType.Chat,
            ToolNames = ["searchContent", "listLeads"],
            AgentNames = ["orders-agent", "crm-agent"],
        });

        return template;
    }

    private static Mock<IAIProfileManager> Manager(AIProfile existing, bool valid)
    {
        var manager = new Mock<IAIProfileManager>();
        manager.Setup(m => m.FindByNameAsync("support", It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        manager.Setup(m => m.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => new AIProfile { ItemId = "generated" });
        manager.Setup(m => m.ValidateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>())).ReturnsAsync(() =>
        {
            var result = new ValidationResultDetails();

            if (!valid)
            {
                result.Fail(new ValidationResult("The profile isn't valid."));
            }

            return result;
        });

        return manager;
    }

    private static CreateAIProfileFromTemplateStep Step(IAIProfileManager manager, IAIProfileTemplateApplicationHandler[] handlers, AIProfileTemplate template = null)
    {
        var templates = new Mock<INamedSourceCatalogManager<AIProfileTemplate>>();
        templates.Setup(m => m.FindByIdAsync("template", It.IsAny<CancellationToken>()))
            .ReturnsAsync(template ?? new AIProfileTemplate { ItemId = "template", Name = "template", Source = AITemplateSources.Profile });

        var tools = new AIToolDefinitionOptions();
        tools.SetTool("searchContent", new AIToolDefinitionEntry(typeof(object)) { Name = "searchContent" });

        return new CreateAIProfileFromTemplateStep(
            manager,
            templates.Object,
            new AIProfileTemplateProfileFactory(
                manager,
                handlers,
                Options.Create(new DefaultAIOptions()),
                Options.Create(tools),
                NullLogger<AIProfileTemplateProfileFactory>.Instance),
            handlers,
            NullLogger<CreateAIProfileFromTemplateStep>.Instance,
            new PassThroughStringLocalizer<CreateAIProfileFromTemplateStep>());
    }

    private static ServiceProvider ProfileHandlers()
        => new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .AddHttpContextAccessor()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(Mock.Of<IAIProfileStore>())
            .AddSingleton(Mock.Of<IAIDeploymentStore>())
            .AddSingleton(services => (ICatalogEntryHandler<AIProfile>)ActivatorUtilities.CreateInstance(
                services,
                typeof(DefaultAIProfileManager).Assembly.GetType("CrestApps.Core.AI.Handlers.AIProfileHandler", throwOnError: true)))
            .BuildServiceProvider();

    private static RecipeExecutionContext Context(JsonObject entry)
        => new()
        {
            Name = CreateAIProfileFromTemplateStep.StepKey,
            Step = new JsonObject
            {
                ["name"] = CreateAIProfileFromTemplateStep.StepKey,
                ["Profiles"] = new JsonArray(entry),
            },
        };

    // A step reports what it refused through the context's errors; the executor may also turn them into an exception.
    private static async Task ExecuteAsync(CreateAIProfileFromTemplateStep step, RecipeExecutionContext context)
    {
        try
        {
            await step.ExecuteAsync(context);
        }
        catch (RecipeExecutionException)
        {
        }
    }

    private sealed class AppliedMarker
    {
        public bool Applied { get; set; }

        public bool IsNew { get; set; }
    }

    private sealed class MarkingHandler : IAIProfileTemplateApplicationHandler
    {
        public Task AppliedAsync(AIProfileTemplateAppliedContext context)
        {
            context.Profile.Put(new AppliedMarker { Applied = true, IsNew = context.IsNew });

            return Task.CompletedTask;
        }
    }
}
