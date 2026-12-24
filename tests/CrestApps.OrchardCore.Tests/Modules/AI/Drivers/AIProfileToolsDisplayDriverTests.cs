using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Endpoints.Api;
using CrestApps.OrchardCore.AI.Tools.Drivers;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Authorization;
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
    public async Task UpdateAsync_KeepsAnUnavailableTool_AndReadsAnOldAliasAsTheToolsName()
    {
        // Arrange: "gone" is no longer registered, as when its feature is off, and "oldWire" is an old name of wire.
        var profile = Profile(saved: ["gone", "oldWire", "lookup"]);
        var driver = CreateDriver(pickable: ["lookup", "notes", "wire", "secret"]);

        // Act
        await driver.UpdateAsync(profile, Post("lookup", "wire"));

        // Assert: the tool comes back with its feature, so it stays.
        Assert.Equal(["gone", "wire", "lookup"], profile.GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task UpdateAsync_ForAUserWhoMayPickEveryTool_RemovesTheUnavailableToolsTheyUnticked()
    {
        // Arrange
        var unticked = Profile(saved: ["gone", "lookup"]);
        var kept = Profile(saved: ["gone", "lookup"]);
        var driver = CreateDriver(pickable: ["lookup"], mayPickEveryTool: true);

        // Act
        await driver.UpdateAsync(unticked, Post("lookup"));
        await driver.UpdateAsync(kept, Post("lookup", "GONE"));

        // Assert
        Assert.Equal(["lookup"], unticked.GetOrCreate<FunctionInvocationMetadata>().Names);
        Assert.Equal(["gone", "lookup"], kept.GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task UpdateAsync_KeepsAnOldAliasOfAToolTheUserMayNotPick_UnderTheToolsName()
    {
        // Arrange
        var profile = Profile(saved: ["gone", "oldWire"]);
        var driver = CreateDriver(pickable: ["lookup"]);

        // Act
        await driver.UpdateAsync(profile, Post());

        // Assert
        Assert.Equal(["gone", "wire"], profile.GetOrCreate<FunctionInvocationMetadata>().Names);
    }

    [Fact]
    public async Task EditAsync_TicksAToolSavedUnderAnOldAliasOrInOtherCasing()
    {
        // Arrange
        var profile = Profile(saved: ["oldWire", "LOOKUP"]);
        var driver = CreateDriver(pickable: ["lookup", "wire", "notes"]);

        // Act
        var model = (await DisplayResultModels.BuildAsync<EditProfileToolsViewModel>(await driver.EditAsync(profile, null)))[0];
        var ticked = model.Tools.Values.SelectMany(entries => entries).Where(entry => entry.IsSelected).Select(entry => entry.ItemId).Order();

        // Assert
        Assert.Equal(["lookup", "wire"], ticked);
    }

    [Fact]
    public async Task EditAsync_ShowsTheUnavailableTools_RemovableOnlyByAUserWhoMayPickEveryTool()
    {
        // Arrange
        var profile = Profile(saved: ["gone", "lookup"]);

        // Act
        var editor = (await DisplayResultModels.BuildAsync<EditProfileToolsViewModel>(await CreateDriver(pickable: ["lookup"]).EditAsync(profile, null)))[0];
        var admin = (await DisplayResultModels.BuildAsync<EditProfileToolsViewModel>(await CreateDriver(pickable: ["lookup"], mayPickEveryTool: true).EditAsync(profile, null)))[0];

        // Assert
        Assert.Equal(["gone"], editor.UnavailableToolNames);
        Assert.False(editor.CanRemoveUnavailableTools);
        Assert.True(admin.CanRemoveUnavailableTools);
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
        var httpContext = new DefaultHttpContext { User = TestSecurity.User("ana") };

        // Act
        var addedResult = await CheckAsync(current, added, httpContext, evaluator, options);
        var removedResult = await CheckAsync(current, removed, httpContext, evaluator, options);
        var forgedResult = await CheckAsync(null, forged, httpContext, evaluator, options);

        // Assert
        Assert.Null(addedResult);
        Assert.Contains("wire", Assert.IsType<ValidationProblem>(removedResult).ProblemDetails.Errors["tools"][0], StringComparison.Ordinal);
        Assert.Contains("secret", forgedResult.ProblemDetails.Errors["tools"][0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProfilesApi_LetsOnlyACallerWhoMayPickEveryToolRemoveAToolThatIsNoLongerRegistered()
    {
        // Arrange
        var current = Profile(saved: ["gone", "lookup"]);
        var changed = Profile(saved: ["lookup"]);
        var httpContext = new DefaultHttpContext { User = TestSecurity.User("ana") };
        var mayPickEveryTool = new FakeAuthorizationService((permission, _) => permission.Name == AIPermissions.AccessAnyAITool.Name);

        // Act
        var refused = await CheckAsync(current, changed, httpContext, Evaluator(["lookup"]), Options());
        var allowed = await CheckAsync(current, changed, httpContext, Evaluator(["lookup"]), Options(), mayPickEveryTool);

        // Assert
        Assert.Contains("gone", refused.ProblemDetails.Errors["tools"][0], StringComparison.Ordinal);
        Assert.Null(allowed);
    }

    [Fact]
    public async Task ProfilesApi_RefusesAddingOrRemovingAnAgentTheCallerMayNotUse()
    {
        // Arrange: ana may use the helper agent only.
        var current = Profile(saved: []);
        current.Put(new AgentInvocationMetadata { Names = ["billing"] });
        var added = Profile(saved: []);
        added.Put(new AgentInvocationMetadata { Names = ["billing", "helper", "admin-agent"] });
        var removed = Profile(saved: []);
        removed.Put(new AgentInvocationMetadata { Names = ["helper"] });
        var authorization = new FakeAuthorizationService((permission, _) => permission.Name == AIPermissions.CreateAIAgentPermission("helper").Name);
        var httpContext = new DefaultHttpContext { User = TestSecurity.User("ana"), RequestServices = AgentGateTestServices.Create(authorization) };

        // Act
        var addedResult = await CheckAsync(current, added, httpContext, Evaluator([]), Options(), authorization);
        var removedResult = await CheckAsync(current, removed, httpContext, Evaluator([]), Options(), authorization);

        // Assert
        Assert.Contains("admin-agent", addedResult.ProblemDetails.Errors["agents"][0], StringComparison.Ordinal);
        Assert.DoesNotContain("helper", addedResult.ProblemDetails.Errors["agents"][0], StringComparison.Ordinal);
        Assert.Contains("billing", removedResult.ProblemDetails.Errors["agents"][0], StringComparison.Ordinal);
    }

    private static Task<ValidationProblem> CheckAsync(
        AIProfile current,
        AIProfile changed,
        HttpContext httpContext,
        IAIToolAccessEvaluator evaluator,
        AIToolDefinitionOptions options,
        IAuthorizationService authorization = null)
    {
        var instances = new Mock<IAIToolInstanceAccessor>();
        instances.Setup(accessor => accessor.GetAccessibleInstancesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        instances.Setup(accessor => accessor.GetAllInstancesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var profileManager = new Mock<IAIProfileManager>();
        profileManager
            .Setup(manager => manager.GetAsync(AIProfileType.Agent, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { Agent("helper"), Agent("billing"), Agent("admin-agent") });

        return AIProfilesApiEndpoints.CheckToolsAsync(
            current,
            changed,
            httpContext,
            evaluator,
            instances.Object,
            options,
            profileManager.Object,
            authorization ?? new FakeAuthorizationService((_, _) => false));
    }

    private static AIProfile Agent(string name)
        => new() { ItemId = name + "-id", Name = name, Type = AIProfileType.Agent };

    private static AIProfile Profile(string[] saved)
    {
        var profile = new AIProfile { ItemId = "support-id", Name = "support" };
        profile.Put(new FunctionInvocationMetadata { Names = saved });

        return profile;
    }

    private static AIProfileToolsDisplayDriver CreateDriver(string[] pickable, bool mayPickEveryTool = false)
        => new(
            Microsoft.Extensions.Options.Options.Create(Options()),
            Evaluator(pickable),
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana") } },
            new FakeAuthorizationService((permission, _) => mayPickEveryTool && permission.Name == AIPermissions.AccessAnyAITool.Name),
            new PassThroughStringLocalizer<AIProfileToolsDisplayDriver>());

    private static AIToolDefinitionOptions Options()
    {
        var services = new ServiceCollection();

        services.AddCoreAITool<LookupTool>("lookup").WithTitle("Lookup").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<NotesTool>("notes").WithTitle("Notes").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<WireTool>("wire").WithTitle("Wire").WithAlias("oldWire").AsRead().AnonymousSafe().Selectable();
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
