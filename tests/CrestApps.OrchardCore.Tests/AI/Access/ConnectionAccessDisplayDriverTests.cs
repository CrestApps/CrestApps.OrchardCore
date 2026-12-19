using System.Linq.Expressions;
using System.Reflection;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.A2A.Drivers;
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
        Assert.False(model.ShowExposure);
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
        var context = await UpdateMcpAsync(new McpConnection { ItemId = "mcp1" }, posted);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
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

    private static async Task<UpdateEditorContext> UpdateMcpAsync(McpConnection connection, PostedRule posted)
    {
        var context = new UpdateEditorContext(Mock.Of<IShape>(), string.Empty, false, string.Empty, Mock.Of<IShapeFactory>(), null, new NameMatchingUpdateModel(posted));

        await CreateMcpDriver().UpdateAsync(connection, context);

        return context;
    }

    private static A2AConnectionAccessDisplayDriver CreateA2ADriver()
        => new(AIToolAccessRuleEditorTestFactory.Create("*"), new PassThroughStringLocalizer<A2AConnectionAccessDisplayDriver>());

    private static McpConnectionAccessDisplayDriver CreateMcpDriver()
        => new(AIToolAccessRuleEditorTestFactory.Create("*"), new PassThroughStringLocalizer<McpConnectionAccessDisplayDriver>());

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
