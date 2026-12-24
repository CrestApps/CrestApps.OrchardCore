using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Tools.Drivers;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// Pins who may make a profile run a kind of tool without asking, that such a change is recorded, and that the editor
/// shows it and can turn it off.
/// </summary>
public sealed class AIToolApprovalProfileAccessTests
{
    private static readonly ClaimsPrincipal _editor = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1")], "Test"));

    /// <summary>
    /// Verifies that only someone who may use any AI tool lets more kinds of tools run without asking, while making them
    /// ask again, or keeping what is saved, needs nothing more.
    /// </summary>
    [Theory]
    [InlineData(false, true, false, false)]
    [InlineData(false, true, true, true)]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, true)]
    public async Task OnlySomeoneWhoMayUseAnyTool_LetsToolsRunWithoutAsking(bool before, bool after, bool mayUseAnyTool, bool allowed)
    {
        // Arrange
        var check = new AIToolApprovalProfileAccessCheck(new FakeAuthorizationService((permission, _) => permission.Name != AIPermissions.AccessAnyAITool.Name || mayUseAnyTool));
        var errors = new Dictionary<string, string[]>();

        // Act
        await check.CheckAsync(new AIProfileCapabilityAccessContext(Profile(before), Profile(after), _editor, errors), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(!allowed, errors.ContainsKey(AIToolApprovalProfileAccessCheck.ErrorKey));
    }

    /// <summary>
    /// Verifies that a new profile that runs tools without asking is checked as a changed one is.
    /// </summary>
    [Fact]
    public async Task ANewProfile_IsCheckedToo()
    {
        // Arrange
        var check = new AIToolApprovalProfileAccessCheck(new FakeAuthorizationService((permission, _) => permission.Name != AIPermissions.AccessAnyAITool.Name));
        var errors = new Dictionary<string, string[]>();

        // Act
        await check.CheckAsync(new AIProfileCapabilityAccessContext(null, Profile(true), _editor, errors), TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(nameof(AIToolKind.Destructive), Assert.Single(errors[AIToolApprovalProfileAccessCheck.ErrorKey]), StringComparison.Ordinal);
    }

    /// <summary>
    /// Verifies that the kinds of tools a profile runs without asking are recorded when they change, as letting more in
    /// when kinds are added.
    /// </summary>
    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    public async Task AChange_IsRecorded(bool before, bool after, bool loosened)
    {
        // Arrange
        var changes = new List<AIToolAccessChangeRecord>();
        var sink = new Mock<IAIToolAccessChangeSink>();
        sink.Setup(s => s.RecordAsync(It.IsAny<AIToolAccessChangeRecord>(), It.IsAny<CancellationToken>()))
            .Callback((AIToolAccessChangeRecord change, CancellationToken _) => changes.Add(change))
            .Returns(Task.CompletedTask);
        using var services = new ServiceCollection().BuildServiceProvider();
        var handler = new AIProfileAccessChangeHandler(new AIToolAccessChangeRecorder(sink.Object, new HttpContextAccessor(), services, NullLogger<AIToolAccessChangeRecorder>.Instance));
        var profile = Profile(before);

        // Act
        await handler.LoadedAsync(new LoadedContext<AIProfile>(profile), TestContext.Current.CancellationToken);
        profile.AlterSettings<AIToolApprovalSettings>(settings => settings.SetRunAllWithoutAsking(after));
        await handler.UpdatedAsync(new UpdatedContext<AIProfile>(profile), TestContext.Current.CancellationToken);

        // Assert
        var change = Assert.Single(changes);
        Assert.Equal(AIProfileAccessChangeHandler.RunsWithoutAsking, change.Setting);
        Assert.Equal(loosened, change.Loosened);
    }

    /// <summary>
    /// Verifies that the editor shows nothing for a profile whose tools ask, names the kinds that don't, and makes them ask
    /// again only when the box is ticked.
    /// </summary>
    [Fact]
    public async Task TheEditor_ShowsTheKinds_AndMakesThemAskAgain()
    {
        // Arrange
        var driver = new AIProfileToolApprovalDisplayDriver();
        var profile = Profile(true);
        var build = new BuildEditorContext(Mock.Of<IShape>(), string.Empty, isNew: false, string.Empty, Mock.Of<IShapeFactory>(), null, new PostedFormUpdateModel(new object()));

        var buildNew = new BuildEditorContext(Mock.Of<IShape>(), string.Empty, isNew: true, string.Empty, Mock.Of<IShapeFactory>(), null, new PostedFormUpdateModel(new object()));

        // Act
        var model = Assert.Single(await DisplayResultModels.BuildAsync<AIProfileToolApprovalViewModel>(driver.Edit(profile, build)));
        var copyNotice = driver.Edit(profile, buildNew);
        await driver.UpdateAsync(profile, PostedFormUpdateModel.CreateContext(new AIProfileToolApprovalViewModel()));
        var kept = AIToolApprovalProfileAccessCheck.GetKindsRunWithoutAsking(profile);
        await driver.UpdateAsync(profile, PostedFormUpdateModel.CreateContext(new AIProfileToolApprovalViewModel { AskAgain = true }));

        // Assert
        Assert.Equal([AIToolKind.Destructive, AIToolKind.External, AIToolKind.Security], model.Kinds.OrderBy(kind => kind.ToString(), StringComparer.Ordinal));
        Assert.Equal(model.Kinds, kept);
        Assert.Null(copyNotice);
        Assert.Empty(AIToolApprovalProfileAccessCheck.GetKindsRunWithoutAsking(profile));
        Assert.Null(driver.Edit(profile, build));
    }

    /// <summary>
    /// Verifies that turning the question off for tools that write, which publish, takes the same permission as for the
    /// others, and that the editor names them and makes them ask again.
    /// </summary>
    [Fact]
    public async Task ToolsThatWrite_CountToo()
    {
        // Arrange
        var profile = Profile(false);
        profile.AlterSettings<AIToolApprovalSettings>(settings => settings.Kinds[nameof(AIToolKind.Write)] = new ToolApprovalRule { Mode = ToolApprovalMode.Never });
        var check = new AIToolApprovalProfileAccessCheck(new FakeAuthorizationService((permission, _) => permission.Name != AIPermissions.AccessAnyAITool.Name));
        var errors = new Dictionary<string, string[]>();
        var driver = new AIProfileToolApprovalDisplayDriver();

        // Act
        await check.CheckAsync(new AIProfileCapabilityAccessContext(Profile(false), profile, _editor, errors), TestContext.Current.CancellationToken);
        var before = AIToolApprovalProfileAccessCheck.GetKindsRunWithoutAsking(profile);
        await driver.UpdateAsync(profile, PostedFormUpdateModel.CreateContext(new AIProfileToolApprovalViewModel { AskAgain = true }));

        // Assert
        Assert.True(errors.ContainsKey(AIToolApprovalProfileAccessCheck.ErrorKey));
        Assert.Equal([AIToolKind.Write], before);
        Assert.Empty(AIToolApprovalProfileAccessCheck.GetKindsRunWithoutAsking(profile));
    }

    private static AIProfile Profile(bool runWithoutAsking)
    {
        var profile = new AIProfile { ItemId = "p1", Name = "support" };
        profile.AlterSettings<AIToolApprovalSettings>(settings => settings.SetRunAllWithoutAsking(runWithoutAsking));

        return profile;
    }
}
