using System.Text.Json;
using CrestApps.OrchardCore.AI.Agent.Roles;
using CrestApps.OrchardCore.AI.Agent.Users;
using CrestApps.OrchardCore.Tests.Agent.Users;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// The user and role tools check no permission of the caller: whoever can chat with the profile may run them, a visitor
/// who is not signed in and a signed-in caller who holds no permission alike. No tool returns a credential. Each JSON schema takes no argument it does not
/// declare, describes each argument and has no argument for a password, a hash or a token.
/// </summary>
public sealed class OrchardUserRoleToolCallerTests
{
    public static TheoryData<string> ToolNames => [.. UserRoleToolCalls.ToolNames];

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RunsWithoutAnyPermissionCheckOfTheCaller(string toolName)
    {
        // Arrange
        var harness = new UserRoleToolHarness
        {
            SignedIn = false,
        };

        using var services = harness.Build();

        var (tool, arguments) = UserRoleToolCalls.Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.DoesNotContain("not allowed", result, StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Object, AgentToolTestContext.ReadJson(result).ValueKind);
        AssertNoCheckOfTheCaller(toolName, services);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task InvokeAsync_WhenTheCallerHoldsNoPermission_RunsWithoutAnyPermissionCheckOfTheCaller(string toolName)
    {
        // Arrange
        var harness = new UserRoleToolHarness
        {
            Authorize = (_, _) => false,
        };

        using var services = harness.Build();

        var (tool, arguments) = UserRoleToolCalls.Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.DoesNotContain("not allowed", result, StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.Object, AgentToolTestContext.ReadJson(result).ValueKind);
        AssertNoCheckOfTheCaller(toolName, services);
    }

    [Theory]
    [InlineData(GetUserTool.TheName)]
    [InlineData(SaveUserTool.TheName)]
    [InlineData(SetUserRolesTool.TheName)]
    [InlineData(DeleteUserTool.TheName)]
    public async Task InvokeAsync_ForAnIdThatMatchesNoUser_SaysSoAndChangesNothing(string toolName)
    {
        // Arrange
        var harness = new UserRoleToolHarness
        {
            Authorize = (_, _) => false,
        };

        using var services = harness.Build();

        var (tool, arguments) = UserRoleToolCalls.Create(toolName);

        arguments["userId"] = "user-missing";

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Contains("no user with the ID 'user-missing'", result, StringComparison.Ordinal);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
        harness.VerifyNothingChanged();
    }

    [Fact]
    public async Task DeleteUser_WhenNobodyIsSignedIn_DeletesTheUser()
    {
        // Arrange
        var harness = new UserRoleToolHarness
        {
            SignedIn = false,
        };

        using var services = harness.Build();

        var (tool, arguments) = UserRoleToolCalls.Create(DeleteUserTool.TheName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.True(AgentToolTestContext.ReadJson(result).GetProperty("deleted").GetBoolean());
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task InvokeAsync_WhenEverySensitiveFieldOfTheUserIsSet_ReturnsNoneOfThem(string toolName)
    {
        // Arrange
        var harness = new UserRoleToolHarness();

        // The fixture is what the test says it is: every field a tool must not return holds a canary.
        Assert.StartsWith(UserRoleToolHarness.Canary, harness.Jane.PasswordHash, StringComparison.Ordinal);
        Assert.StartsWith(UserRoleToolHarness.Canary, harness.Jane.SecurityStamp, StringComparison.Ordinal);
        Assert.StartsWith(UserRoleToolHarness.Canary, harness.Jane.ResetToken, StringComparison.Ordinal);
        Assert.All(harness.Jane.UserTokens, token => Assert.StartsWith(UserRoleToolHarness.Canary, token.Value, StringComparison.Ordinal));
        Assert.All(harness.Jane.LoginInfos, login => Assert.StartsWith(UserRoleToolHarness.Canary, login.ProviderKey, StringComparison.Ordinal));
        Assert.All(harness.Jane.UserClaims, claim => Assert.StartsWith(UserRoleToolHarness.Canary, claim.ClaimValue, StringComparison.Ordinal));

        using var services = harness.Build();

        var (tool, arguments) = UserRoleToolCalls.Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.DoesNotContain("not allowed", result, StringComparison.Ordinal);
        Assert.DoesNotContain(UserRoleToolHarness.Canary, result, StringComparison.OrdinalIgnoreCase);

        // The call ran: the result is the JSON of a tool that did its work, not a refusal that names nothing.
        Assert.Equal(JsonValueKind.Object, AgentToolTestContext.ReadJson(result).ValueKind);
    }

    [Theory]
    [InlineData("userId", "user-jane")]
    [InlineData("userName", "jane")]
    [InlineData("email", "jane@contoso.com")]
    public async Task GetUser_HoweverTheUserIsFound_ReturnsTheAllowListedFieldsOnly(string argument, string value)
    {
        // Arrange
        var harness = new UserRoleToolHarness();

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetUserTool(), services, new()
        {
            [argument] = value,
        });

        // Assert
        var user = AgentToolTestContext.ReadJson(result).GetProperty("user");

        Assert.DoesNotContain(UserRoleToolHarness.Canary, result, StringComparison.OrdinalIgnoreCase);

        string[] expected =
        [
            "culture",
            "customSettings",
            "email",
            "emailConfirmed",
            "enabled",
            "externalLoginProviders",
            "failedSignInCount",
            "hasPassword",
            "isSiteOwner",
            "lockedOut",
            "lockedOutUntil",
            "phoneNumber",
            "phoneNumberConfirmed",
            "roles",
            "timeZone",
            "timeZoneId",
            "twoFactorEnabled",
            "userId",
            "userName",
        ];

        Assert.Equal(expected, user.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void JsonSchema_ClosesTheArgumentsDescribesEachOneAndTakesNoCredential(string toolName)
    {
        // Arrange
        var (tool, _) = UserRoleToolCalls.Create(toolName);

        // Act
        var schema = tool.JsonSchema;

        // Assert
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal(JsonValueKind.False, schema.GetProperty("additionalProperties").ValueKind);
        Assert.Equal(JsonValueKind.Array, schema.GetProperty("required").ValueKind);

        var properties = schema.GetProperty("properties").EnumerateObject().ToList();

        Assert.All(properties, property => Assert.False(string.IsNullOrWhiteSpace(property.Value.GetProperty("description").GetString())));
        Assert.All(schema.GetProperty("required").EnumerateArray(), required => Assert.Contains(properties, property => property.Name == required.GetString()));

        // Anything a model sends has been through the AI provider and the chat history, so no tool takes a credential.
        Assert.All(properties, property =>
        {
            Assert.DoesNotContain("password", property.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("hash", property.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("token", property.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secret", property.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("stamp", property.Name, StringComparison.OrdinalIgnoreCase);
        });
    }

    // explainUserAccess and getRoleDetails ask the authorization service about the user or the role they explain;
    // no tool asks it about the caller.
    private static void AssertNoCheckOfTheCaller(string toolName, IServiceProvider services)
    {
        if (toolName is ExplainUserAccessTool.TheName or GetRoleDetailsTool.TheName)
        {
            return;
        }

        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }
}
