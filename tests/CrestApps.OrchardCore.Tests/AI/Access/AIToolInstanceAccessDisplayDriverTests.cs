using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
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
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone, Kind = AIToolKind.Read });

        // Act
        await CreateDriver(held: AIPermissions.AccessAnyAITool.Name).UpdateAsync(instance, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var access = instance.GetOrCreate<AIToolInstanceAccessMetadata>();
        Assert.Equal(AIToolCallers.Anyone, access.Callers);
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
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Default, Kind = AIToolKind.Read });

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
        // Arrange: a permission other than the instance's own lets other callers in, so it also needs AccessAnyAITool.
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel
        {
            Callers = AIToolCallers.Permissions,
            Permissions = [_manageOrders.Name, _manageOrders.Name],
            Kind = AIToolKind.External,
            RequiresApproval = true,
        });

        // Act
        await CreateDriverHolding(AIPermissions.AccessAnyAITool.Name, _manageOrders.Name).UpdateAsync(instance, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var access = instance.GetOrCreate<AIToolInstanceAccessMetadata>();
        Assert.Equal(AIToolCallers.Permissions, access.Callers);
        Assert.Equal([_manageOrders.Name], access.Permissions);
        Assert.True(access.RequiresApproval);
    }

    [Fact]
    public async Task UpdateAsync_SwappingToAnotherHeldPermission_NeedsAccessAnyAITool()
    {
        // Arrange: the editor holds the new permission, which hands the instance to every role that holds it.
        var refused = CreatePermissionInstance(_manageRefunds.Name);
        var allowed = CreatePermissionInstance(_manageRefunds.Name);
        var refusedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = [_manageOrders.Name], Kind = AIToolKind.External });
        var allowedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = [_manageOrders.Name], Kind = AIToolKind.External });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(refused, refusedContext);
        await CreateDriverHolding(AIPermissions.AccessAnyAITool.Name, _manageOrders.Name).UpdateAsync(allowed, allowedContext);

        // Assert
        Assert.False(refusedContext.Updater.ModelState.IsValid);
        Assert.Equal([_manageRefunds.Name], refused.GetOrCreate<AIToolInstanceAccessMetadata>().Permissions);
        Assert.True(allowedContext.Updater.ModelState.IsValid);
        Assert.Equal([_manageOrders.Name], allowed.GetOrCreate<AIToolInstanceAccessMetadata>().Permissions);
    }

    [Fact]
    public async Task UpdateAsync_FromTheDefaultToAnotherPermission_NeedsAccessAnyAITool()
    {
        // Arrange: the default is the instance's own permission, so naming another one lets its holders in.
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = [_manageOrders.Name], Kind = AIToolKind.External });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(instance, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.Contains(context.Updater.ModelState.Keys, key => key.EndsWith(nameof(AIToolAccessRuleViewModel.Callers), StringComparison.Ordinal));
        Assert.Equal(AIToolCallers.Default, instance.GetOrCreate<AIToolInstanceAccessMetadata>().Callers);
    }

    [Fact]
    public async Task UpdateAsync_NarrowingThePermissions_NeedsNoAnyPermission()
    {
        // Arrange
        var instance = CreatePermissionInstance(_manageOrders.Name, _manageRefunds.Name);
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Permissions, Permissions = [_manageOrders.Name], Kind = AIToolKind.External });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(instance, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal([_manageOrders.Name], instance.GetOrCreate<AIToolInstanceAccessMetadata>().Permissions);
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

    [Theory]
    [InlineData(AIToolCallers.Anyone)]
    [InlineData(AIToolCallers.SignedInUsers)]
    public async Task UpdateAsync_MoreCallers_NeedsAccessAnyAITool(AIToolCallers callers)
    {
        // Arrange
        var refused = CreateSearchInstance(AIToolCallers.Default, AIToolKind.Read, false);
        var allowed = CreateSearchInstance(AIToolCallers.Default, AIToolKind.Read, false);
        var refusedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = callers, Kind = AIToolKind.Read });
        var allowedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = callers, Kind = AIToolKind.Read });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(refused, refusedContext);
        await CreateDriver(held: AIPermissions.AccessAnyAITool.Name).UpdateAsync(allowed, allowedContext);

        // Assert
        Assert.False(refusedContext.Updater.ModelState.IsValid);
        Assert.Equal(AIToolCallers.Default, refused.GetOrCreate<AIToolInstanceAccessMetadata>().Callers);
        Assert.True(allowedContext.Updater.ModelState.IsValid);
        Assert.Equal(callers, allowed.GetOrCreate<AIToolInstanceAccessMetadata>().Callers);
    }

    [Fact]
    public async Task UpdateAsync_ALowerKind_NeedsAccessAnyAITool()
    {
        // Arrange
        var refused = CreateSearchInstance(AIToolCallers.Default, AIToolKind.Write, false);
        var allowed = CreateSearchInstance(AIToolCallers.Default, AIToolKind.Write, false);
        var refusedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Default, Kind = AIToolKind.Read });
        var allowedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Default, Kind = AIToolKind.Read });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(refused, refusedContext);
        await CreateDriver(held: AIPermissions.AccessAnyAITool.Name).UpdateAsync(allowed, allowedContext);

        // Assert
        Assert.False(refusedContext.Updater.ModelState.IsValid);
        Assert.Equal(AIToolKind.Write, refused.GetOrCreate<AIToolInstanceAccessMetadata>().Kind);
        Assert.True(allowedContext.Updater.ModelState.IsValid);
        Assert.Equal(AIToolKind.Read, allowed.GetOrCreate<AIToolInstanceAccessMetadata>().Kind);
    }

    [Fact]
    public async Task UpdateAsync_TurningApprovalOff_NeedsAccessAnyAITool()
    {
        // Arrange
        var refused = CreateSearchInstance(AIToolCallers.Default, AIToolKind.Read, true);
        var allowed = CreateSearchInstance(AIToolCallers.Default, AIToolKind.Read, true);
        var refusedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Default, Kind = AIToolKind.Read, RequiresApproval = false });
        var allowedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Default, Kind = AIToolKind.Read, RequiresApproval = false });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(refused, refusedContext);
        await CreateDriver(held: AIPermissions.AccessAnyAITool.Name).UpdateAsync(allowed, allowedContext);

        // Assert
        Assert.False(refusedContext.Updater.ModelState.IsValid);
        Assert.True(refused.GetOrCreate<AIToolInstanceAccessMetadata>().RequiresApproval);
        Assert.True(allowedContext.Updater.ModelState.IsValid);
        Assert.False(allowed.GetOrCreate<AIToolInstanceAccessMetadata>().RequiresApproval);
    }

    [Fact]
    public async Task UpdateAsync_FewerCallersOrMoreApproval_NeedsNoAnyPermission()
    {
        // Arrange
        var instance = CreateSearchInstance(AIToolCallers.Anyone, AIToolKind.Read, false);
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.SignedInUsers, Kind = AIToolKind.Write, RequiresApproval = true });

        // Act
        await CreateDriver(held: _manageOrders.Name).UpdateAsync(instance, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var access = instance.GetOrCreate<AIToolInstanceAccessMetadata>();
        Assert.Equal(AIToolCallers.SignedInUsers, access.Callers);
        Assert.Equal(AIToolKind.Write, access.Kind);
        Assert.True(access.RequiresApproval);
    }

    private static AIToolInstance CreateSearchInstance(AIToolCallers callers, AIToolKind kind, bool requiresApproval)
    {
        var instance = new AIToolInstance { ItemId = "i1", Name = "docs", Source = _searchSource };
        instance.Put(new AIToolInstanceAccessMetadata { Callers = callers, Kind = kind, RequiresApproval = requiresApproval });

        return instance;
    }

    private static AIToolInstance CreatePermissionInstance(params string[] permissions)
    {
        var instance = new AIToolInstance { ItemId = "i1", Name = "orders", Source = _httpSource };
        instance.Put(new AIToolInstanceAccessMetadata { Callers = AIToolCallers.Permissions, Permissions = [.. permissions], Kind = AIToolKind.External });

        return instance;
    }

    private static AIToolInstanceAccessDisplayDriver CreateDriver(string held = null)
        => CreateDriverHolding(held is null ? [] : [held]);

    private static AIToolInstanceAccessDisplayDriver CreateDriverHolding(params string[] held)
    {
        var options = new AIOptions();
        options.AddToolInstanceSource(_httpSource, entry => entry.Access = new AIToolInstanceSourceAccess { MinimumKind = AIToolKind.External });
        options.AddToolInstanceSource(_searchSource, entry => entry.Access = new AIToolInstanceSourceAccess { MinimumKind = AIToolKind.Read, AllowsAnyone = true });

        var ruleEditor = AIToolAccessRuleEditorTestFactory.CreateHolding(held);

        return new AIToolInstanceAccessDisplayDriver(
            ruleEditor,
            Options.Create(options),
            new PassThroughStringLocalizer<AIToolInstanceAccessDisplayDriver>());
    }
}
