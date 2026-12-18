using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Endpoints.Api;
using CrestApps.OrchardCore.AI.Tools.Drivers;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// What the tool checkboxes on an AI profile save. A user changes only the tools they may pick: a tampered post adds
/// nothing, and a tool someone with more access chose stays, also when the user may pick no tool at all.
/// </summary>
public sealed class AIProfileToolsDisplayDriverTests
{
    [Fact]
    public async Task UpdateAsync_DoesNotSaveATickedToolTheUserMayNotPick()
    {
        // Arrange
        var profile = Profile(saved: []);
        var driver = CreateDriver(pickable: ["lookup"]);

        // Act: a forged post ticks the tool the user may not pick.
        await driver.UpdateAsync(profile, Post("lookup", "wire"));

        // Assert
        Assert.Equal(["lookup"], profile.GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task UpdateAsync_KeepsAToolSomeoneWithMoreAccessChose()
    {
        // Arrange
        var profile = Profile(saved: ["wire", "lookup"]);
        var driver = CreateDriver(pickable: ["lookup", "notes"]);

        // Act: the user unticks lookup and ticks notes; wire isn't on their form.
        await driver.UpdateAsync(profile, Post("notes"));

        // Assert
        Assert.Equal(["wire", "notes"], profile.GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task UpdateAsync_WhenTheUserMayPickNoTool_KeepsTheSavedTools()
    {
        // Arrange
        var profile = Profile(saved: ["wire", "lookup"]);
        var driver = CreateDriver(pickable: []);

        // Act
        await driver.UpdateAsync(profile, Post());

        // Assert
        Assert.Equal(["wire", "lookup"], profile.GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task EditAsync_ShowsTheKeptToolsWithoutLettingTheUserChangeThem()
    {
        // Arrange
        var profile = Profile(saved: ["wire"]);
        var driver = CreateDriver(pickable: []);

        // Act
        var model = (await DisplayResultModels.BuildAsync<EditProfileToolsViewModel>(await driver.EditAsync(profile, null)))[0];

        // Assert
        Assert.Empty(model.Tools);
        Assert.Equal(["wire"], model.KeptTools.Select(tool => tool.ItemId));
    }

    [Fact]
    public async Task ProfilesApi_RefusesAddingOrRemovingAToolTheCallerMayNotPick()
    {
        // Arrange
        var current = Profile(saved: ["wire"]);
        var added = Profile(saved: ["wire", "notes"]);
        var removed = Profile(saved: ["lookup"]);
        var forged = Profile(saved: ["wire", "secret"]);
        var options = Options();
        var evaluator = Evaluator(["lookup", "notes"]);
        var instances = new Mock<IAIToolInstanceAccessor>();
        instances.Setup(accessor => accessor.GetAccessibleInstancesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        var httpContext = new DefaultHttpContext { User = TestSecurity.User("ana") };

        // Act
        var addedResult = await AIProfilesApiEndpoints.CheckToolsAsync(current, added, httpContext, evaluator, instances.Object, options);
        var removedResult = await AIProfilesApiEndpoints.CheckToolsAsync(current, removed, httpContext, evaluator, instances.Object, options);
        var forgedResult = await AIProfilesApiEndpoints.CheckToolsAsync(null, forged, httpContext, evaluator, instances.Object, options);

        // Assert
        Assert.Null(addedResult);
        Assert.Contains("wire", Assert.IsType<ValidationProblem>(removedResult).ProblemDetails.Errors["tools"][0], StringComparison.Ordinal);
        Assert.Contains("secret", forgedResult.ProblemDetails.Errors["tools"][0], StringComparison.Ordinal);
    }

    private static AIProfile Profile(string[] saved)
    {
        var profile = new AIProfile { ItemId = "support-id", Name = "support" };
        profile.Put(new FunctionInvocationMetadata { Names = saved });

        return profile;
    }

    private static AIProfileToolsDisplayDriver CreateDriver(string[] pickable)
        => new(
            Microsoft.Extensions.Options.Options.Create(Options()),
            Evaluator(pickable),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana") } },
            new PassThroughStringLocalizer<AIProfileToolsDisplayDriver>());

    private static AIToolDefinitionOptions Options()
    {
        var services = new ServiceCollection();

        services.AddCoreAITool<LookupTool>("lookup").WithTitle("Lookup").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<NotesTool>("notes").WithTitle("Notes").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<WireTool>("wire").WithTitle("Wire").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<SecretTool>("secret").WithTitle("Secret").AsRead().AnonymousSafe().Selectable();

        var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;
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

    private sealed class SecretTool : StubTool;
}
