using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Plaid;
using CrestApps.OrchardCore.Plaid.AI;
using CrestApps.OrchardCore.Plaid.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Modules.Reports.Designer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Security.Permissions;
using PlaidAIToolsStartup = CrestApps.OrchardCore.Plaid.AIToolsStartup;

namespace CrestApps.OrchardCore.Tests.Plaid;

/// <summary>
/// <c>testPlaidConnection</c> tests the saved Plaid settings as the Test button of Settings › Plaid does, through the
/// same tester: it says whether Plaid answered, what Plaid refused, or that Plaid is not set up, needs Manage Plaid
/// settings, and never returns the secret or the link token.
/// </summary>
public sealed class TestPlaidConnectionToolTests
{
    [Fact]
    public async Task SaysTheSettingsWork_WithoutTheSecretOrTheToken()
    {
        // Arrange
        var context = new PlaidTestContext();
        context.Handler.Answer("link/token/create", """{"link_token":"link-sandbox-1","request_id":"r"}""");
        using var services = Services(context, TestSecurity.User("pat"), PlaidPermissions.ManagePlaidSettings);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new TestPlaidConnectionTool(), services);

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("works").GetBoolean());
        Assert.Equal("Sandbox", json.GetProperty("environment").GetString());
        Assert.DoesNotContain("secret-1", result, StringComparison.Ordinal);
        Assert.DoesNotContain("link-sandbox-1", result, StringComparison.Ordinal);
        Assert.Single(context.Handler.CallsTo("link/token/create"));
    }

    [Fact]
    public async Task SaysWhatPlaidRefused_OrThatPlaidIsNotSetUp()
    {
        // Arrange
        var refusing = new PlaidTestContext();
        refusing.Handler.Error("link/token/create", "INVALID_INPUT", "INVALID_API_KEYS");
        var unset = new PlaidTestContext();
        unset.Credentials.Credentials = null;
        using var refusingServices = Services(refusing, TestSecurity.User("pat"), PlaidPermissions.ManagePlaidSettings);
        using var unsetServices = Services(unset, TestSecurity.User("pat"), PlaidPermissions.ManagePlaidSettings);

        // Act
        var refused = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new TestPlaidConnectionTool(), refusingServices));
        var notSetUp = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new TestPlaidConnectionTool(), unsetServices));

        // Assert
        Assert.False(refused.GetProperty("works").GetBoolean());
        Assert.Equal(("Refused", "INVALID_API_KEYS"), (refused.GetProperty("outcome").GetString(), refused.GetProperty("errorCode").GetString()));
        Assert.Equal("NotSetUp", notSetUp.GetProperty("outcome").GetString());
        Assert.Empty(unset.Handler.Calls);
    }

    [Fact]
    public async Task RefusesACallerWhoIsNotSignedIn_OrWithoutThePermission()
    {
        // Arrange
        var context = new PlaidTestContext();
        using var anonymous = Services(context, new ClaimsPrincipal(new ClaimsIdentity()), PlaidPermissions.ManagePlaidSettings);
        using var noPermission = Services(context, TestSecurity.User("kim"));

        // Act
        var answers = new[]
        {
            await AgentToolTestContext.InvokeAsync(new TestPlaidConnectionTool(), anonymous),
            await AgentToolTestContext.InvokeAsync(new TestPlaidConnectionTool(), noPermission),
        };

        // Assert
        Assert.All(answers, answer => Assert.Equal(TestPlaidConnectionTool.NotAllowedMessage, answer));
        Assert.Empty(context.Handler.Calls);
    }

    [Fact]
    public void ThePlaidStartup_RegistersTheTool_WithoutApproval()
    {
        // Arrange
        var services = new ServiceCollection();

        new PlaidAIToolsStartup(new PassThroughStringLocalizer<PlaidAIToolsStartup>()).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        // Act
        var tool = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools[TestPlaidConnectionTool.TheName];

        // Assert
        Assert.Equal("Test Plaid Connection", tool.Title);
        Assert.Equal("Banking", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.False(tool.RequiresApproval);
    }

    private static ServiceProvider Services(PlaidTestContext context, ClaimsPrincipal user, params Permission[] grants)
    {
        var services = new ServiceCollection();

        services.AddSingleton<IUserAccessor>(new Caller(user));
        services.AddSingleton(TestSecurity.Granting(grants));
        services.AddSingleton(new PlaidConnectionTester(context.Credentials, new FixedPlaidLinkSite(), context.Client));

        return services.BuildServiceProvider();
    }

    private sealed class Caller : IUserAccessor
    {
        public Caller(ClaimsPrincipal user)
        {
            User = user;
        }

        public ClaimsPrincipal User { get; set; }
    }
}
