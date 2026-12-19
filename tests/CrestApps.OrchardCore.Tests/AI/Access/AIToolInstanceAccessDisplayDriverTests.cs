using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Tools.Drivers;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.Options;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The "Who may use it" card of a tool instance stores the rule within what the instance's source requires, and
/// refuses what CrestApps.Core's catalog validation refuses.
/// </summary>
public sealed class AIToolInstanceAccessDisplayDriverTests
{
    private const string _httpSource = "http-test";
    private const string _searchSource = "search-test";

    private static readonly Permission _manageOrders = AIToolAccessRuleEditorTestFactory.ManageOrders;
    private static readonly Permission _manageRefunds = AIToolAccessRuleEditorTestFactory.ManageRefunds;

    [Fact]
    public async Task UpdateAsync_Anyone_OnASourceThatDoesNotAllowIt_IsRefused()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone, Kind = AIToolKind.External });

        // Act
        await CreateDriver().UpdateAsync(instance, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task UpdateAsync_Anyone_OnASourceThatAllowsIt_IsSaved()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "docs", Source = _searchSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone, Kind = AIToolKind.Read, ExposeToMcp = true });

        // Act
        await CreateDriver().UpdateAsync(instance, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var access = instance.GetOrCreate<AIToolInstanceAccessMetadata>();
        Assert.Equal(AIToolCallers.Anyone, access.Callers);
        Assert.True(access.ExposeToMcp);
        Assert.False(access.ExposeToWebMcp);
    }

    [Fact]
    public async Task UpdateAsync_Anyone_OnADestructiveInstance_IsRefusedEvenWhenTheSourceAllowsAnyone()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "docs", Source = _searchSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone, Kind = AIToolKind.Destructive });

        // Act
        await CreateDriver().UpdateAsync(instance, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task UpdateAsync_AKindBelowTheSourcesMinimum_IsRaisedToIt()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.SignedInUsers, Kind = AIToolKind.Read });

        // Act
        await CreateDriver().UpdateAsync(instance, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(AIToolKind.External, instance.GetOrCreate<AIToolInstanceAccessMetadata>().Kind);
    }

    [Fact]
    public async Task UpdateAsync_PermissionsTheEditorDoesNotHold_AreRefused()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel
        {
            Callers = AIToolCallers.Permissions,
            Permissions = [_manageRefunds.Name],
            Kind = AIToolKind.External,
        });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(instance, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task UpdateAsync_UnknownPermissionsOrNone_AreRefused()
    {
        // Arrange
        var unknown = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = ["NoSuchPermission"], Kind = AIToolKind.External });
        var none = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = [], Kind = AIToolKind.External });

        // Act
        await CreateDriver(held: "*").UpdateAsync(new AIToolInstance { ItemId = "i1", Name = "a", Source = _httpSource }, unknown);
        await CreateDriver(held: "*").UpdateAsync(new AIToolInstance { ItemId = "i2", Name = "b", Source = _httpSource }, none);

        // Assert
        Assert.False(unknown.Updater.ModelState.IsValid);
        Assert.False(none.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task UpdateAsync_AHeldPermission_IsSaved()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel
        {
            Callers = AIToolCallers.Permissions,
            Permissions = [_manageOrders.Name, _manageOrders.Name],
            Kind = AIToolKind.External,
            RequiresApproval = true,
        });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(instance, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var access = instance.GetOrCreate<AIToolInstanceAccessMetadata>();
        Assert.Equal(AIToolCallers.Permissions, access.Callers);
        Assert.Equal([_manageOrders.Name], access.Permissions);
        Assert.True(access.RequiresApproval);
    }

    [Fact]
    public async Task Edit_ShowsTheSourcesMinimumKind_AndHidesAnyoneWhereItIsNotAllowed()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };

        // Act
        var model = Assert.Single(await DisplayResultModels.BuildAsync<AIToolAccessRuleViewModel>(CreateDriver().Edit(instance, null)));

        // Assert
        Assert.Equal(AIToolKind.External, model.MinimumKind);
        Assert.Equal(AIToolKind.External, model.Kind);
        Assert.DoesNotContain(AIToolKind.Read, model.KindOptions);
        Assert.DoesNotContain(AIToolKind.Write, model.KindOptions);
        Assert.False(model.AllowsAnyone);
        Assert.Equal(AIToolCallers.Default, model.Callers);
        Assert.Equal("AccessAITool_tool_instance_orders", model.DefaultPermissionName);
    }

    private static AIToolInstanceAccessDisplayDriver CreateDriver(string held = null)
    {
        var options = new AIOptions();
        options.AddToolInstanceSource(_httpSource, entry => entry.Access = new AIToolInstanceSourceAccess { MinimumKind = AIToolKind.External });
        options.AddToolInstanceSource(_searchSource, entry => entry.Access = new AIToolInstanceSourceAccess { MinimumKind = AIToolKind.Read, AllowsAnyone = true });

        var ruleEditor = AIToolAccessRuleEditorTestFactory.Create(held);

        return new AIToolInstanceAccessDisplayDriver(
            ruleEditor,
            Options.Create(options),
            new PassThroughStringLocalizer<AIToolInstanceAccessDisplayDriver>());
    }
}
