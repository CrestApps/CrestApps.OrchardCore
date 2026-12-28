using System.Linq.Expressions;
using System.Reflection;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.A2A.Drivers;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Moq;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The "Who may use it" cards of remote MCP and A2A connections store a connection rule (External when not set) and,
/// for MCP, a rule per remote tool, and refuse what CrestApps.Core's catalog validation refuses.
/// </summary>
public sealed class ConnectionAccessDisplayDriverTests
{
    [Fact]
    public async Task A2A_Edit_ShowsExternalAndTheConnectionsOwnPermission()
    {
        // Arrange
        var connection = new A2AConnection { ItemId = "a2a1", DisplayText = "Partner" };

        // Act
        var model = Assert.Single(await DisplayResultModels.BuildAsync<AIToolAccessRuleViewModel>(CreateA2ADriver().Edit(connection, null)));

        // Assert
        Assert.Equal(AIToolKind.External, model.Kind);
        Assert.Equal("AccessA2AConnection_a2a1", model.DefaultPermissionName);
        Assert.True(model.ShowKind);
    }

    [Fact]
    public async Task A2A_UpdateAsync_SavesTheRule()
    {
        // Arrange
        var connection = new A2AConnection { ItemId = "a2a1", DisplayText = "Partner" };
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.SignedInUsers, Kind = AIToolKind.Read, RequiresApproval = true });

        // Act
        await CreateA2ADriver().UpdateAsync(connection, context);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.True(connection.TryGet<A2AConnectionAccessMetadata>(out var access));
        Assert.Equal(AIToolCallers.SignedInUsers, access.Callers);
        Assert.Equal(AIToolKind.Read, access.Kind);
        Assert.True(access.RequiresApproval);
    }

    [Fact]
    public async Task A2A_UpdateAsync_AnyoneOnADestructiveConnection_IsRefused()
    {
        // Arrange
        var context = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone, Kind = AIToolKind.Destructive });

        // Act
        await CreateA2ADriver().UpdateAsync(new A2AConnection { ItemId = "a2a1" }, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
    }

    [Fact]
    public async Task Mcp_UpdateAsync_StoresOnlyTheToolsThatOverrideTheConnection()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "mcp1", DisplayText = "GitHub" };
        var posted = new PostedRule
        {
            Callers = AIToolCallers.SignedInUsers,
            Kind = AIToolKind.External,
            Tools =
            [
                new McpToolAccessRowViewModel { Name = "search", Callers = AIToolCallers.Anyone, Kind = AIToolKind.Read },
                new McpToolAccessRowViewModel { Name = "list", Callers = AIToolCallers.Default, Kind = AIToolKind.Unspecified },
                new McpToolAccessRowViewModel { Name = "delete_repo", Kind = AIToolKind.Destructive, RequiresApproval = true },
            ],
        };

        Accept(connection, "search", "list", "delete_repo");

        // Act
        var context = await UpdateMcpAsync(connection, posted);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.True(connection.TryGet<McpConnectionAccessMetadata>(out var access));
        Assert.Equal(AIToolCallers.SignedInUsers, access.Callers);
        Assert.Equal(["delete_repo", "search"], access.Tools.Keys.Order());
        Assert.Equal(AIToolCallers.Anyone, access.Tools["search"].Callers);
        Assert.Equal(AIToolKind.Destructive, access.Tools["delete_repo"].Kind);
    }

    [Fact]
    public async Task Mcp_UpdateAsync_AnyoneOnAToolThatTakesADestructiveConnectionKind_IsRefused()
    {
        // Arrange
        var posted = new PostedRule
        {
            Callers = AIToolCallers.SignedInUsers,
            Kind = AIToolKind.Destructive,
            Tools = [new McpToolAccessRowViewModel { Name = "drop", Callers = AIToolCallers.Anyone, Kind = AIToolKind.Unspecified }],
        };

        // Act
        var context = await UpdateMcpAsync(Accept(new McpConnection { ItemId = "mcp1" }, "drop"), posted);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
    }

    /// <summary>
    /// Verifies that a posted row for a tool the server never listed and nobody accepted is not saved: such a rule would
    /// only make the connection look usable.
    /// </summary>
    [Fact]
    public async Task Mcp_UpdateAsync_ARowForAToolNobodyAccepted_IsNotSaved()
    {
        // Arrange
        var connection = Accept(new McpConnection { ItemId = "mcp1" }, "search");
        var posted = new PostedRule
        {
            Kind = AIToolKind.Read,
            Tools =
            [
                new McpToolAccessRowViewModel { Name = "search", Callers = AIToolCallers.SignedInUsers, Kind = AIToolKind.Unspecified },
                new McpToolAccessRowViewModel { Name = "made_up", Callers = AIToolCallers.SignedInUsers, Kind = AIToolKind.Unspecified },
            ],
        };

        // Act
        var context = await UpdateMcpAsync(connection, posted);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(["search"], connection.GetOrCreate<McpConnectionAccessMetadata>().Tools.Keys);
    }

    /// <summary>
    /// Verifies that a tool's own rule stays on its tool when the server changes only the case of the tool's name: the
    /// row of the renamed tool shows the stricter rule, loosening it is still refused without the "any" permission, and
    /// the rule is kept once, under the tool's new name.
    /// </summary>
    [Fact]
    public async Task Mcp_UpdateAsync_ARuleSavedUnderAnotherCase_StaysOnItsTool()
    {
        // Arrange
        var connection = Accept(new McpConnection { ItemId = "mcp1" }, "Delete_Records");
        connection.Put(new McpConnectionAccessMetadata
        {
            Kind = AIToolKind.Read,
            Tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal)
            {
                ["delete_records"] = new() { Kind = AIToolKind.Destructive, RequiresApproval = true },
            },
        });

        var posted = new PostedRule
        {
            Kind = AIToolKind.Read,
            Tools = [new McpToolAccessRowViewModel { Name = "Delete_Records", Callers = AIToolCallers.Default, Kind = AIToolKind.Unspecified }],
        };

        // Act
        var model = (await DisplayResultModels.BuildAsync<McpConnectionToolAccessViewModel>(CreateMcpDriver().Edit(connection, null)))[0];
        var context = await UpdateMcpAsync(connection, posted, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);

        // Assert
        var row = Assert.Single(model.Tools);
        Assert.Equal(AIToolKind.Destructive, row.Kind);
        Assert.False(context.Updater.ModelState.IsValid);
        var kept = Assert.Single(connection.GetOrCreate<McpConnectionAccessMetadata>().Tools);
        Assert.Equal("Delete_Records", kept.Key);
        Assert.Equal(AIToolKind.Destructive, kept.Value.Kind);
        Assert.True(kept.Value.RequiresApproval);
    }

    /// <summary>
    /// Verifies that when a tool's rule is stored under two casings, the editor shows the rule the gate enforces (Core's
    /// <see cref="McpConnectionAccessMetadata.GetToolSettings"/>), not whichever casing was stored first.
    /// </summary>
    [Fact]
    public async Task Mcp_Edit_ARuleStoredUnderTwoCasings_ShowsTheOneTheGateEnforces()
    {
        // Arrange: the looser casing is stored first; the gate enforces the exact name of the accepted tool.
        var connection = Accept(new McpConnection { ItemId = "mcp1" }, "Search");
        var access = new McpConnectionAccessMetadata
        {
            Tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal)
            {
                ["search"] = new() { Callers = AIToolCallers.Anyone },
                ["Search"] = new() { Callers = AIToolCallers.SignedInUsers },
            },
        };
        connection.Put(access);

        // Act
        var model = (await DisplayResultModels.BuildAsync<McpConnectionToolAccessViewModel>(CreateMcpDriver().Edit(connection, null)))[0];

        // Assert
        Assert.Equal(AIToolCallers.SignedInUsers, access.GetToolSettings("Search").Callers);
        var row = Assert.Single(model.Tools);
        Assert.Equal("Search", row.Name);
        Assert.Equal(AIToolCallers.SignedInUsers, row.Callers);
        Assert.Same(access.GetToolSettings("Search"), McpConnectionAccessDisplayDriver.GetRules(connection, access)["search"]);
    }

    /// <summary>
    /// Verifies that when no rule is stored under the accepted tool's exact name, the editor shows the strictest of the
    /// other casings, which is the one the gate enforces, though the looser casing comes first in ordinal order.
    /// </summary>
    [Fact]
    public async Task Mcp_Edit_WithoutTheExactName_ShowsTheStrictestOtherCasing()
    {
        // Arrange
        var connection = Accept(new McpConnection { ItemId = "mcp1" }, "Search");
        var access = new McpConnectionAccessMetadata
        {
            Tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal)
            {
                ["SEARCH"] = new() { Callers = AIToolCallers.Anyone },
                ["search"] = new() { Callers = AIToolCallers.SignedInUsers },
            },
        };
        connection.Put(access);

        // Act
        var model = (await DisplayResultModels.BuildAsync<McpConnectionToolAccessViewModel>(CreateMcpDriver().Edit(connection, null)))[0];

        // Assert
        Assert.Equal(AIToolCallers.SignedInUsers, access.GetToolSettings("Search").Callers);
        var row = Assert.Single(model.Tools);
        Assert.Equal(AIToolCallers.SignedInUsers, row.Callers);
    }

    [Fact]
    public async Task Mcp_Edit_ListsAcceptedToolsAndOverrides()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "mcp1", DisplayText = "GitHub" };
        connection.Put(new McpConnectionToolPins { Tools = new Dictionary<string, string>(StringComparer.Ordinal) { ["search"] = "h1" } });
        connection.Put(new McpConnectionAccessMetadata
        {
            Tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal)
            {
                ["old_tool"] = new() { Callers = AIToolCallers.SignedInUsers },
            },
        });

        // Act
        var model = Assert.Single(await DisplayResultModels.BuildAsync<McpConnectionToolAccessViewModel>(CreateMcpDriver().Edit(connection, null)));

        // Assert
        Assert.Equal(["old_tool", "search"], model.Tools.Select(tool => tool.Name));
        Assert.Equal(AIToolCallers.SignedInUsers, model.Tools[0].Callers);
        Assert.Equal(AIToolCallers.Default, model.Tools[1].Callers);
    }

    [Fact]
    public async Task Mcp_Edit_ListsAcceptedTools_WhenTheConnectionNeverSavedARule()
    {
        // Arrange: a connection from before access rules, whose tools were accepted since.
        var connection = Accept(new McpConnection { ItemId = "mcp1", DisplayText = "GitHub" }, "search");

        // Act
        var model = Assert.Single(await DisplayResultModels.BuildAsync<McpConnectionToolAccessViewModel>(CreateMcpDriver().Edit(connection, null)));

        // Assert
        var tool = Assert.Single(model.Tools);
        Assert.Equal("search", tool.Name);
        Assert.Equal(AIToolCallers.Default, tool.Callers);
    }

    [Fact]
    public async Task Mcp_Edit_ListsNoToolRows_ForAConnectionWhoseToolsNobodyAccepted()
    {
        // Arrange: a connection without stored pins offers no tools, so there is no tool to set a rule for.
        var connection = new McpConnection { ItemId = "mcp1", DisplayText = "GitHub" };

        // Act
        var model = Assert.Single(await DisplayResultModels.BuildAsync<McpConnectionToolAccessViewModel>(CreateMcpDriver().Edit(connection, null)));

        // Assert
        Assert.Empty(model.Tools);
    }

    [Fact]
    public async Task Mcp_Edit_EachToolRowKeepsItsSavedPermissionsTheSiteNoLongerKnows()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "mcp1" };
        connection.Put(new McpConnectionAccessMetadata
        {
            Tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal)
            {
                ["search"] = new() { Callers = AIToolCallers.Permissions, Permissions = ["RemovedFeaturePermission"] },
            },
        });

        // Act
        var model = Assert.Single(await DisplayResultModels.BuildAsync<McpConnectionToolAccessViewModel>(CreateMcpDriver().Edit(connection, null)));

        // Assert
        var option = Assert.Single(model.Tools[0].PermissionOptions, option => option.Value == "RemovedFeaturePermission");
        Assert.True(option.Selected);
        Assert.Contains(model.Tools[0].PermissionOptions, option => option.Value == AIToolAccessRuleEditorTestFactory.ManageOrders.Name);
    }

    [Fact]
    public async Task A2A_UpdateAsync_TurningApprovalOffOrMoreCallers_NeedsAccessAnyA2AConnection()
    {
        // Arrange
        var refused = CreateA2AConnection();
        var allowed = CreateA2AConnection();
        var refusedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone, Kind = AIToolKind.Read, RequiresApproval = false });
        var allowedContext = PostedFormUpdateModel.CreateContext(new AIToolAccessRuleViewModel { Callers = AIToolCallers.Anyone, Kind = AIToolKind.Read, RequiresApproval = false });

        // Act
        await CreateA2ADriver(AIToolAccessRuleEditorTestFactory.ManageOrders.Name).UpdateAsync(refused, refusedContext);
        await CreateA2ADriver(AIToolAccessPermissions.AccessAnyA2AConnection.Name).UpdateAsync(allowed, allowedContext);

        // Assert
        Assert.False(refusedContext.Updater.ModelState.IsValid);
        var kept = refused.GetOrCreate<A2AConnectionAccessMetadata>();
        Assert.Equal(AIToolCallers.Default, kept.Callers);
        Assert.Equal(AIToolKind.Write, kept.Kind);
        Assert.True(kept.RequiresApproval);
        Assert.True(allowedContext.Updater.ModelState.IsValid);
        var saved = allowed.GetOrCreate<A2AConnectionAccessMetadata>();
        Assert.Equal(AIToolCallers.Anyone, saved.Callers);
        Assert.Equal(AIToolKind.Read, saved.Kind);
        Assert.False(saved.RequiresApproval);
    }

    [Fact]
    public async Task Mcp_UpdateAsync_LooseningTheConnectionOrATool_NeedsAccessAnyMcpConnection()
    {
        // Arrange
        var posted = new PostedRule
        {
            Callers = AIToolCallers.Anyone,
            Kind = AIToolKind.Read,
            Tools = [new McpToolAccessRowViewModel { Name = "search", Callers = AIToolCallers.Anyone, Kind = AIToolKind.Read }],
        };

        // Act
        var refused = CreateMcpConnection();
        var refusedContext = await UpdateMcpAsync(refused, posted, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);
        var allowed = CreateMcpConnection();
        var allowedContext = await UpdateMcpAsync(allowed, posted, AIToolAccessPermissions.AccessAnyMcpConnection.Name);

        // Assert
        Assert.False(refusedContext.Updater.ModelState.IsValid);
        var kept = refused.GetOrCreate<McpConnectionAccessMetadata>();
        Assert.Equal(AIToolCallers.Default, kept.Callers);
        Assert.Equal(AIToolKind.Write, kept.Kind);
        Assert.Equal(AIToolKind.Destructive, kept.Tools["search"].Kind);
        Assert.Equal(AIToolCallers.Default, kept.Tools["search"].Callers);
        Assert.True(allowedContext.Updater.ModelState.IsValid);
        var saved = allowed.GetOrCreate<McpConnectionAccessMetadata>();
        Assert.Equal(AIToolCallers.Anyone, saved.Callers);
        Assert.Equal(AIToolKind.Read, saved.Tools["search"].Kind);
    }

    [Fact]
    public async Task Mcp_UpdateAsync_AToolRowThatTurnsItsApprovalOff_NeedsAccessAnyMcpConnection()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "mcp1" };
        connection.Put(new McpConnectionAccessMetadata
        {
            Kind = AIToolKind.Read,
            Tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal)
            {
                ["search"] = new() { RequiresApproval = true },
            },
        });

        var posted = new PostedRule
        {
            Kind = AIToolKind.Read,
            Tools = [new McpToolAccessRowViewModel { Name = "search", Kind = AIToolKind.Unspecified, RequiresApproval = false }],
        };

        // Act
        var context = await UpdateMcpAsync(connection, posted, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.True(connection.GetOrCreate<McpConnectionAccessMetadata>().Tools["search"].RequiresApproval);
    }

    [Fact]
    public async Task Mcp_UpdateAsync_AStoredOverrideWhoseRowIsNotPosted_IsKept()
    {
        // Arrange: a crafted post that leaves the row out would otherwise drop the stricter rule of the tool.
        var connection = new McpConnection { ItemId = "mcp1" };
        connection.Put(new McpConnectionAccessMetadata
        {
            Kind = AIToolKind.Read,
            Tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal)
            {
                ["delete_repo"] = new() { Kind = AIToolKind.Destructive, RequiresApproval = true },
                ["search"] = new() { Callers = AIToolCallers.SignedInUsers },
            },
        });

        var posted = new PostedRule
        {
            Kind = AIToolKind.Read,
            Tools = [new McpToolAccessRowViewModel { Name = "search", Callers = AIToolCallers.Default, Kind = AIToolKind.Unspecified }],
        };

        // Act
        var context = await UpdateMcpAsync(connection, posted, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        var access = connection.GetOrCreate<McpConnectionAccessMetadata>();
        var kept = access.Tools["delete_repo"];
        Assert.Equal(AIToolKind.Destructive, kept.Kind);
        Assert.True(kept.RequiresApproval);
        Assert.False(access.Tools.ContainsKey("search"));
    }

    [Fact]
    public async Task Mcp_UpdateAsync_AToolRowThatSwapsItsPermission_NeedsAccessAnyMcpConnection()
    {
        // Arrange: the editor holds the new permission, which would hand the tool to every role that holds it.
        var connection = new McpConnection { ItemId = "mcp1" };
        connection.Put(new McpConnectionAccessMetadata
        {
            Kind = AIToolKind.Read,
            Tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal)
            {
                ["search"] = new() { Callers = AIToolCallers.Permissions, Permissions = [AIToolAccessRuleEditorTestFactory.ManageRefunds.Name] },
            },
        });

        var posted = new PostedRule
        {
            Kind = AIToolKind.Read,
            Tools = [new McpToolAccessRowViewModel { Name = "search", Callers = AIToolCallers.Permissions, Permissions = [AIToolAccessRuleEditorTestFactory.ManageOrders.Name], Kind = AIToolKind.Unspecified }],
        };

        // Act
        var context = await UpdateMcpAsync(connection, posted, AIToolAccessRuleEditorTestFactory.ManageOrders.Name);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.Equal([AIToolAccessRuleEditorTestFactory.ManageRefunds.Name], connection.GetOrCreate<McpConnectionAccessMetadata>().Tools["search"].Permissions);
    }

    private static McpConnection Accept(McpConnection connection, params string[] tools)
    {
        connection.Put(new McpConnectionToolPins { Tools = tools.ToDictionary(tool => tool, tool => "hash-" + tool, StringComparer.Ordinal) });

        return connection;
    }

    private static A2AConnection CreateA2AConnection()
    {
        var connection = new A2AConnection { ItemId = "a2a1" };
        connection.Put(new A2AConnectionAccessMetadata { Kind = AIToolKind.Write, RequiresApproval = true });

        return connection;
    }

    private static McpConnection CreateMcpConnection()
    {
        var connection = new McpConnection { ItemId = "mcp1" };
        connection.Put(new McpConnectionAccessMetadata
        {
            Kind = AIToolKind.Write,
            Tools = new Dictionary<string, AIToolConnectionAccessSettings>(StringComparer.Ordinal)
            {
                ["search"] = new() { Kind = AIToolKind.Destructive },
            },
        });

        return Accept(connection, "search");
    }

    private static async Task<UpdateEditorContext> UpdateMcpAsync(McpConnection connection, PostedRule posted, string held = "*")
    {
        var context = new UpdateEditorContext(Mock.Of<IShape>(), string.Empty, false, string.Empty, Mock.Of<IShapeFactory>(), null, new NameMatchingUpdateModel(posted));

        await CreateMcpDriver(held).UpdateAsync(connection, context);

        return context;
    }

    private static A2AConnectionAccessDisplayDriver CreateA2ADriver(string held = "*")
        => new(AIToolAccessRuleEditorTestFactory.Create(held), new PassThroughStringLocalizer<A2AConnectionAccessDisplayDriver>());

    private static McpConnectionAccessDisplayDriver CreateMcpDriver(string held = "*")
        => new(AIToolAccessRuleEditorTestFactory.Create(held), new PassThroughStringLocalizer<McpConnectionAccessDisplayDriver>());

    /// <summary>
    /// The form the MCP connection editor posts: the connection's rule and the rows of its tools, which bind to two
    /// view models under the same prefix.
    /// </summary>
    private sealed class PostedRule : AIToolAccessRuleViewModel
    {
        public List<McpToolAccessRowViewModel> Tools { get; set; } = [];
    }

    /// <summary>
    /// Fills any view model a driver binds with the posted values of the properties of the same name, as model binding
    /// does from one form whose fields several view models share.
    /// </summary>
    private sealed class NameMatchingUpdateModel : IUpdateModel
    {
        private readonly object _posted;

        public NameMatchingUpdateModel(object posted)
        {
            _posted = posted;
        }

        public ModelStateDictionary ModelState { get; } = new();

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model)
            where TModel : class
            => TryUpdateModelAsync(model, string.Empty);

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix)
            where TModel : class
        {
            foreach (var property in typeof(TModel).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var posted = _posted.GetType().GetProperty(property.Name);

                if (property.CanWrite && posted is not null && property.PropertyType.IsAssignableFrom(posted.PropertyType))
                {
                    property.SetValue(model, posted.GetValue(_posted));
                }
            }

            return Task.FromResult(true);
        }

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix, params Expression<Func<TModel, object>>[] includeExpressions)
            where TModel : class
            => TryUpdateModelAsync(model, prefix);

        public bool TryValidateModel(object model)
            => true;

        public bool TryValidateModel(object model, string prefix)
            => true;
    }
}
