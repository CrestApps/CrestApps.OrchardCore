using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.Workflows.Drivers;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// What the tool checkboxes of the "AI Completion using Direct Config" workflow task save and show. They follow the
/// rules of the profile editors: a user sees and changes only the tools they may pick, a forged post adds nothing, and a
/// tool someone with more access chose stays.
/// </summary>
public sealed class AICompletionWithConfigToolsDisplayDriverTests
{
    [Fact]
    public async Task UpdateAsync_DoesNotSaveATickedToolTheUserMayNotPick()
    {
        // Arrange
        var task = Task(saved: []);
        var driver = CreateDriver(pickable: ["lookup"]);

        // Act: a forged post ticks the tool the user may not pick.
        await driver.UpdateAsync(task, Post("lookup", "wire"));

        // Assert
        Assert.Equal(["lookup"], task.Interaction.ToolNames);
    }

    [Fact]
    public async Task UpdateAsync_KeepsAToolSomeoneWithMoreAccessChose()
    {
        // Arrange
        var task = Task(saved: ["wire", "lookup"]);
        var driver = CreateDriver(pickable: ["lookup", "notes"]);

        // Act: the user unticks lookup and ticks notes; wire isn't on their form.
        await driver.UpdateAsync(task, Post("notes"));

        // Assert
        Assert.Equal(["wire", "notes"], task.Interaction.ToolNames);
    }

    [Fact]
    public async Task EditAsync_ListsOnlyTheToolsTheUserMayPick_AndShowsTheOthersAsKept()
    {
        // Arrange
        var task = Task(saved: ["wire"]);
        var driver = CreateDriver(pickable: ["lookup"]);

        // Act
        var model = (await DisplayResultModels.BuildAsync<EditProfileToolsViewModel>(await driver.EditAsync(task, null)))[0];

        // Assert
        Assert.Equal(["lookup"], model.Tools.Values.SelectMany(entries => entries).Select(entry => entry.ItemId));
        Assert.Equal(["wire"], model.KeptTools.Select(entry => entry.ItemId));
    }

    [Fact]
    public async Task EditAsync_ShowsNothing_WhenTheUserMayPickNoToolAndNoneIsSaved()
    {
        // Arrange
        var driver = CreateDriver(pickable: []);

        // Act
        var result = await driver.EditAsync(Task(saved: []), null);

        // Assert
        Assert.Null(result);
    }

    private static AICompletionWithConfigTask Task(string[] saved)
    {
        var task = new AICompletionWithConfigTask(null, null, null, null, null, null, null, new PassThroughStringLocalizer<AICompletionWithConfigTask>());
        var interaction = task.Interaction;

        interaction.ToolNames = [.. saved];
        task.Interaction = interaction;

        return task;
    }

    private static AICompletionWithConfigToolsDisplayDriver CreateDriver(string[] pickable)
        => new(
            Microsoft.Extensions.Options.Options.Create(Options()),
            Evaluator(pickable),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana") } },
            new FakeAuthorizationService((_, _) => false),
            new PassThroughStringLocalizer<AICompletionWithConfigToolsDisplayDriver>());

    private static AIToolDefinitionOptions Options()
    {
        var services = new ServiceCollection();

        services.AddCoreAITool<LookupTool>("lookup").WithTitle("Lookup").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<NotesTool>("notes").WithTitle("Notes").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<WireTool>("wire").WithTitle("Wire").AsRead().AnonymousSafe().Selectable();

        return services.BuildServiceProvider().GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;
    }

    private static IAIToolAccessEvaluator Evaluator(string[] pickable)
    {
        var evaluator = new Mock<IAIToolAccessEvaluator>();
        evaluator
            .Setup(service => service.IsAuthorizedAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>()))
            .ReturnsAsync((ClaimsPrincipal _, string name) => pickable.Contains(name, StringComparer.OrdinalIgnoreCase));

        return evaluator.Object;
    }

    private static UpdateEditorContext Post(params string[] ticked)
        => PostedFormUpdateModel.CreateContext(new EditProfileToolsViewModel { SelectedToolNames = ticked });

    private abstract class StubTool : AIFunction
    {
        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>(null);
    }

    private sealed class LookupTool : StubTool;

    private sealed class NotesTool : StubTool;

    private sealed class WireTool : StubTool;
}
