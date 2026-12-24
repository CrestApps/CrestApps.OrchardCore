using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Moq;
using OrchardCore.Security;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Api;

/// <summary>
/// Review 8, G6: the editor lets only people who may manage data connections pick one, because a data source that uses a
/// connection reads with its credentials. The data source API holds its callers to the same rule.
/// </summary>
public sealed class AISourceCatalogApiConnectionTests
{
    private const string Id = "4ds00000000000000000000001";
    private const string MetadataName = "AzureAISearchSourceMetadata";
    private const string ConnectionId = "4qkc7h2m9x1r5t8v3w6y0z2b4d";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_BindsADataConnection_OnlyForSomeoneWhoMayManageDataConnections(bool mayManageConnections)
    {
        // Arrange
        var manager = new InMemorySources();
        var body = Body();
        var context = Context();

        // Act
        var result = await AISourceCatalogApi.CreateAsync(body, "data-sources", "data source", AIPermissions.ManageAIDataSources, context, Authorization(), manager, Picker(context, mayManageConnections));

        // Assert
        if (mayManageConnections)
        {
            Assert.IsType<Created<AIDataSource>>(result.Result);
            Assert.Single(manager.Entries);
        }
        else
        {
            Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ProblemHttpResult>(result.Result).StatusCode);
            Assert.Empty(manager.Entries);
        }
    }

    [Fact]
    public async Task Create_RefusesADataConnection_WhileNoEditorCanPickOne()
    {
        // Arrange: with neither external source feature on, nothing can check the permission.
        var manager = new InMemorySources();
        var body = Body();

        // Act
        var result = await AISourceCatalogApi.CreateAsync(body, "data-sources", "data source", AIPermissions.ManageAIDataSources, Context(), Authorization(), manager);

        // Assert
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ProblemHttpResult>(result.Result).StatusCode);
        Assert.Empty(manager.Entries);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("4qkc7h2m9x1r5t8v3w6y0z2b4e")]
    public async Task Update_RefusesAnAddedOrChangedDataConnection_WithoutManageDataConnections(string storedConnectionId)
    {
        // Arrange
        var stored = Stored();

        if (storedConnectionId is not null)
        {
            stored.Properties["DataConnectionReference"] = new JsonObject { ["ConnectionId"] = storedConnectionId };
        }

        var manager = Manager(stored);
        var body = new JsonObject { ["Properties"] = new JsonObject { ["DataConnectionReference"] = new JsonObject { ["ConnectionId"] = ConnectionId } } };
        var context = Context();

        // Act
        var result = await AISourceCatalogApi.UpdateAsync(Id, body, AIPermissions.ManageAIDataSources, context, Authorization(), manager, Picker(context, mayManageConnections: false));

        // Assert
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ProblemHttpResult>(result.Result).StatusCode);
        Assert.Equal(0, manager.Saves);
    }

    [Fact]
    public async Task Update_KeepsTheStoredDataConnection_WithoutManageDataConnections()
    {
        // Arrange: as in the editor, someone who may not pick a connection keeps the stored one.
        var stored = Stored();
        stored.Properties["DataConnectionReference"] = new JsonObject { ["ConnectionId"] = ConnectionId };
        var manager = Manager(stored);
        var body = new JsonObject { ["Properties"] = new JsonObject { [MetadataName] = new JsonObject { ["IndexName"] = "policies-v2" } } };
        var context = Context();

        // Act
        var result = await AISourceCatalogApi.UpdateAsync(Id, body, AIPermissions.ManageAIDataSources, context, Authorization(), manager, Picker(context, mayManageConnections: false));

        // Assert
        Assert.IsType<Ok<AIDataSource>>(result.Result);
        Assert.Equal(ConnectionId, manager.LastSaved["DataConnectionReference"]["ConnectionId"].GetValue<string>());
    }

    // The editors' connection picker, for a caller who may or may not manage data connections.
    private static AIDataSourceConnectionPicker Picker(HttpContext context, bool mayManageConnections)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                mayManageConnections || !requirements.OfType<PermissionRequirement>().Any(requirement => requirement.Permission.Name == DataConnectorPermissions.ManageDataConnections.Name)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        return new AIDataSourceConnectionPicker(authorization.Object, new HttpContextAccessor { HttpContext = context }, new PassThroughStringLocalizer<AIDataSourceConnectionPicker>(), Mock.Of<IDataConnectionResolver>());
    }

    private static AIDataSource Stored()
    {
        var dataSource = new AIDataSource { ItemId = Id, Source = "AzureAISearch", DisplayText = "Policies" };
        dataSource.Properties[MetadataName] = new JsonObject
        {
            ["Endpoint"] = "https://search.vendor.example/",
            ["AuthenticationType"] = "ApiKey",
            ["ApiKey"] = "stored-key",
            ["IndexName"] = "policies",
        };

        return dataSource;
    }

    private static JsonObject Body()
        => new()
        {
            ["Source"] = "AzureAISearch",
            ["DisplayText"] = "Mine",
            ["Properties"] = new JsonObject
            {
                [MetadataName] = new JsonObject
                {
                    ["Endpoint"] = "https://search.vendor.example/",
                    ["AuthenticationType"] = "ApiKey",
                    ["ApiKey"] = "plain-key",
                    ["IndexName"] = "policies",
                },
                ["DataConnectionReference"] = new JsonObject { ["ConnectionId"] = ConnectionId },
            },
        };

    private static InMemorySources Manager(AIDataSource stored)
    {
        var manager = new InMemorySources();
        manager.Entries.Add(stored);

        return manager;
    }

    private static IAuthorizationService Authorization()
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        return authorization.Object;
    }

    private static DefaultHttpContext Context()
        => new() { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "manager")], "Test")) };

    /// <summary>
    /// A data source manager kept in memory that applies JSON as the catalog handler does (the posted properties replace
    /// the stored ones) and records what each save wrote, as a store that writes the record when it is saved.
    /// </summary>
    private sealed class InMemorySources : ISourceCatalogManager<AIDataSource>
    {
        public List<AIDataSource> Entries { get; } = [];

        public int Saves { get; private set; }

        public JsonObject LastSaved { get; private set; }

        public ValueTask<AIDataSource> FindByIdAsync(string id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Entries.FirstOrDefault(entry => entry.ItemId == id));

        public ValueTask<IEnumerable<AIDataSource>> GetAllAsync(CancellationToken cancellationToken = default)
            => ValueTask.FromResult<IEnumerable<AIDataSource>>(Entries.ToList());

        public ValueTask<PageResult<AIDataSource>> PageAsync<TQuery>(int page, int pageSize, TQuery context, CancellationToken cancellationToken = default)
            where TQuery : QueryContext
            => throw new NotSupportedException();

        public ValueTask<bool> DeleteAsync(AIDataSource model, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Entries.Remove(model));

        public ValueTask CreateAsync(AIDataSource model, CancellationToken cancellationToken = default)
        {
            Entries.Add(model);

            return ValueTask.CompletedTask;
        }

        public ValueTask UpdateAsync(AIDataSource model, JsonNode data, CancellationToken cancellationToken = default)
        {
            CatalogDeploymentSerializer.Populate(model, data);
            Saves++;
            LastSaved = JsonSerializer.SerializeToNode(model.Properties, CatalogDeploymentSerializer.Options).AsObject();

            return ValueTask.CompletedTask;
        }

        public ValueTask<ValidationResultDetails> ValidateAsync(AIDataSource model, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new ValidationResultDetails());

        public ValueTask<AIDataSource> NewAsync(string source, JsonNode data, CancellationToken cancellationToken = default)
        {
            var entry = new AIDataSource { Source = source };

            CatalogDeploymentSerializer.Populate(entry, data);
            entry.Source = source;

            return ValueTask.FromResult(entry);
        }

        public ValueTask<IEnumerable<AIDataSource>> GetAsync(string source, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<IEnumerable<AIDataSource>>(Entries.Where(entry => entry.Source == source).ToList());

        public ValueTask<IEnumerable<AIDataSource>> FindBySourceAsync(string source, CancellationToken cancellationToken = default)
            => GetAsync(source, cancellationToken);
    }
}
