using System.Security.Claims;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Drivers;
using CrestApps.OrchardCore.AI.Chat.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Tools.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// The post-session tool editor and the tool instance accessor the editors read: kept and unavailable tools are shown, a
/// tool saved under an old alias is ticked, and every stored instance is known, whoever may pick it.
/// </summary>
public sealed class AIToolPickerEditorsTests
{
    [Fact]
    public async Task PostSession_EditAsync_ShowsKeptAndUnavailableTools_AndTicksAnAlias()
    {
        // Arrange: ana may pick lookup and wire; secret was chosen by someone with more access, gone is unavailable.
        var profile = new AIProfile { ItemId = "support-id", Name = "support" };
        profile.AlterSettings<AIProfilePostSessionSettings>(settings =>
        {
            settings.ToolNames = ["oldWire", "secret", "gone"];
            settings.ToolInstanceNames = ["hidden-instance", "deleted-instance"];
        });

        var driver = CreatePostSessionDriver(pickable: ["lookup", "wire"], instances: ["hidden-instance"], accessibleInstances: []);

        // Act
        var model = (await DisplayResultModels.BuildAsync<AIProfilePostSessionViewModel>(await driver.EditAsync(profile, null)))[0];
        var ticked = model.PostSessionTools.Values.SelectMany(entries => entries).Where(entry => entry.IsSelected).Select(entry => entry.ItemId);

        // Assert
        Assert.Equal(["wire"], ticked);
        Assert.Equal(["secret"], model.KeptTools.Select(tool => tool.ItemId));
        Assert.Equal(["gone"], model.UnavailableToolNames);
        Assert.Equal(["hidden-instance"], model.KeptToolInstanceNames);
    }

    [Fact]
    public async Task PostSession_UpdateAsync_KeepsKeptAndUnavailableTools()
    {
        // Arrange
        var profile = new AIProfile { ItemId = "support-id", Name = "support" };
        profile.AlterSettings<AIProfilePostSessionSettings>(settings => settings.ToolNames = ["secret", "gone", "lookup"]);
        var driver = CreatePostSessionDriver(pickable: ["lookup", "wire"], instances: [], accessibleInstances: []);

        // Act: ana unticks lookup and ticks wire.
        await driver.UpdateAsync(profile, PostedFormUpdateModel.CreateContext(new AIProfilePostSessionViewModel { SelectedPostSessionToolNames = ["wire"] }));

        // Assert
        Assert.Equal(["secret", "gone", "wire"], profile.GetSettings<AIProfilePostSessionSettings>().ToolNames);
    }

    [Fact]
    public async Task InstanceAccessor_GetAllInstancesAsync_ListsEveryInstance_WhoeverMayPickThem()
    {
        // Arrange
        var catalog = new Mock<ISourceCatalog<AIToolInstance>>();
        catalog.Setup(store => store.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { new AIToolInstance { ItemId = "1", Name = "open" }, new AIToolInstance { ItemId = "2", Name = "closed" } });
        var evaluator = new Mock<IAIToolAccessEvaluator>();
        evaluator.Setup(service => service.IsAuthorizedAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>())).ReturnsAsync(false);
        var accessor = new DefaultAIToolInstanceAccessor(
            [catalog.Object],
            evaluator.Object,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana") } });
        var withoutFeature = new DefaultAIToolInstanceAccessor([], evaluator.Object, new HttpContextAccessor());

        // Act
        var all = await accessor.GetAllInstancesAsync(TestContext.Current.CancellationToken);
        var accessible = await accessor.GetAccessibleInstancesAsync(TestContext.Current.CancellationToken);
        var none = await withoutFeature.GetAllInstancesAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["open", "closed"], all.Select(instance => instance.Name));
        Assert.Empty(accessible);
        Assert.Empty(none);
    }

    private static AIProfilePostSessionDisplayDriver CreatePostSessionDriver(string[] pickable, string[] instances, string[] accessibleInstances)
    {
        var instanceAccessor = new Mock<IAIToolInstanceAccessor>();
        instanceAccessor.Setup(accessor => accessor.GetAllInstancesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(instances.Select(name => new AIToolInstance { ItemId = name, Name = name }).ToList());
        instanceAccessor.Setup(accessor => accessor.GetAccessibleInstancesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(accessibleInstances.Select(name => new AIToolInstance { ItemId = name, Name = name }).ToList());

        var evaluator = new Mock<IAIToolAccessEvaluator>();
        evaluator.Setup(service => service.IsAuthorizedAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>()))
            .ReturnsAsync((ClaimsPrincipal _, string name) => pickable.Contains(name, StringComparer.OrdinalIgnoreCase));

        return new AIProfilePostSessionDisplayDriver(
            Microsoft.Extensions.Options.Options.Create(Options()),
            evaluator.Object,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana") } },
            instanceAccessor.Object,
            new FakeAuthorizationService((_, _) => false),
            new PassThroughStringLocalizer<AIProfilePostSessionDisplayDriver>());
    }

    private static AIToolDefinitionOptions Options()
    {
        var services = new ServiceCollection();

        services.AddCoreAITool<LookupTool>("lookup").WithTitle("Lookup").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<WireTool>("wire").WithTitle("Wire").WithAlias("oldWire").AsRead().AnonymousSafe().Selectable();
        services.AddCoreAITool<SecretTool>("secret").WithTitle("Secret").AsRead().AnonymousSafe().Selectable();

        return services.BuildServiceProvider().GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value;
    }

    private abstract class StubTool : AIFunction
    {
        protected override ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
            => ValueTask.FromResult<object>(null);
    }

    private sealed class LookupTool : StubTool;

    private sealed class WireTool : StubTool;

    private sealed class SecretTool : StubTool;
}
