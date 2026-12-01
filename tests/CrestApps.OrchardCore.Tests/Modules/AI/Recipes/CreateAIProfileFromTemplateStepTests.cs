using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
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
        Assert.Same(existing, Assert.Single(manager.Invocations, invocation => invocation.Method.Name == nameof(IAIProfileManager.UpdateAsync)).Arguments[0]);
        manager.Verify(m => m.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()), Times.Never);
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
        manager.Verify(m => m.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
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

    private static CreateAIProfileFromTemplateStep Step(IAIProfileManager manager, IAIProfileTemplateApplicationHandler[] handlers)
    {
        var templates = new Mock<INamedSourceCatalogManager<AIProfileTemplate>>();
        templates.Setup(m => m.FindByIdAsync("template", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIProfileTemplate { ItemId = "template", Name = "template", Source = AITemplateSources.Profile });

        // No tool has a permission here, so the exposure check finds nothing to refuse.
        var exposureValidator = new AIProfileToolExposureValidator(
            Mock.Of<IAuthorizationService>(),
            Options.Create(new AIToolPermissionOptions()),
            Options.Create(new IdentityOptions()),
            new PassThroughStringLocalizer<AIProfileToolExposureValidator>());

        return new CreateAIProfileFromTemplateStep(
            manager,
            templates.Object,
            handlers,
            exposureValidator,
            NullLogger<CreateAIProfileFromTemplateStep>.Instance,
            new PassThroughStringLocalizer<CreateAIProfileFromTemplateStep>());
    }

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
    }

    private sealed class MarkingHandler : IAIProfileTemplateApplicationHandler
    {
        public Task AppliedAsync(AIProfileTemplateAppliedContext context)
        {
            context.Profile.Put(new AppliedMarker { Applied = true });

            return Task.CompletedTask;
        }
    }
}
