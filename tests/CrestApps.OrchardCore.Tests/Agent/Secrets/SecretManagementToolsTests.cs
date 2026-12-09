using CrestApps.OrchardCore.AI.Agent.Secrets;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agent.Secrets;

/// <summary>
/// O11: a secret is deleted from its writable store, moved between writable stores without its value passing through
/// the result, and the caller needs the permission to manage secrets.
/// </summary>
public sealed class SecretManagementToolsTests
{
    [Fact]
    public async Task DeleteSecret_RemovesItFromItsStore_AndRefusesAReadOnlyStore()
    {
        // Arrange
        var doubles = new SecretToolDoubles();
        using var services = Build(doubles);

        // Act
        var deleted = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new DeleteSecretTool(), services, new() { ["name"] = "Smtp.Password" }));
        var readOnly = await AgentToolTestContext.InvokeAsync(new DeleteSecretTool(), services, new() { ["name"] = "Twilio.AuthToken" });

        // Assert
        Assert.True(deleted.GetProperty("deleted").GetBoolean());
        Assert.Equal("Database", deleted.GetProperty("store").GetString());
        Assert.StartsWith("Nothing was deleted: the store 'Configuration' is read-only", readOnly, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MoveSecretsToStore_MovesOneSecret_WithoutReturningItsValue()
    {
        // Arrange
        var doubles = new SecretToolDoubles();
        using var services = Build(doubles);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new MoveSecretsToStoreTool(), services, new()
        {
            ["sourceStore"] = "Database",
            ["destinationStore"] = "AzureKeyVault",
            ["name"] = "Smtp.Password",
        });

        // Assert
        Assert.Contains("Smtp.Password", AgentToolTestContext.ReadJson(result).GetProperty("moved").GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain(SecretToolDoubles.Canary, result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MoveSecretsToStore_RefusesAReadOnlyOrTheSameStore()
    {
        // Arrange
        var doubles = new SecretToolDoubles();
        using var services = Build(doubles);

        // Act
        var same = await AgentToolTestContext.InvokeAsync(new MoveSecretsToStoreTool(), services, new() { ["sourceStore"] = "Database", ["destinationStore"] = "Database" });
        var readOnly = await AgentToolTestContext.InvokeAsync(new MoveSecretsToStoreTool(), services, new() { ["sourceStore"] = "Configuration", ["destinationStore"] = "Database" });

        // Assert
        Assert.StartsWith("Nothing was moved: give two different writable stores", same, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was moved: give two different writable stores", readOnly, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSecretTools_RefuseACallerWithoutThePermission()
    {
        // Arrange
        var doubles = new SecretToolDoubles();
        using var services = Build(doubles, (permission, _) => permission.Name != "ManageSecrets");

        // Act
        var delete = await AgentToolTestContext.InvokeAsync(new DeleteSecretTool(), services, new() { ["name"] = "Smtp.Password" });
        var move = await AgentToolTestContext.InvokeAsync(new MoveSecretsToStoreTool(), services, new() { ["sourceStore"] = "Database", ["destinationStore"] = "AzureKeyVault" });
        var migrate = await AgentToolTestContext.InvokeAsync(new MigrateCredentialsToSecretsTool(), services);

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, delete);
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, move);
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, migrate);
    }

    private static ServiceProvider Build(SecretToolDoubles doubles, Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        doubles.AddTo(services);

        return services.BuildServiceProvider();
    }
}
