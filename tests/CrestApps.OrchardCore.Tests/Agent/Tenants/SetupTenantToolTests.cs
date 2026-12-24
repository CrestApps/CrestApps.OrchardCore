using CrestApps.OrchardCore.AI.Agent.Tenants;
using OrchardCore.Abstractions.Setup;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;

namespace CrestApps.OrchardCore.Tests.Agent.Tenants;

/// <summary>
/// The tool sets up a tenant with the address and the database it checked, and a setup that is refused or fails leaves the
/// settings the site keeps in memory as they were.
/// </summary>
public sealed class SetupTenantToolTests
{
    [Fact]
    public async Task InvokeAsync_AppliesTheHostThePrefixAndTheDatabaseItWasGiven()
    {
        // Arrange
        var harness = new TenantToolHarness();
        var tenant = harness.AddTenant("tenant1", prefix: "old", running: false);

        tenant["DatabaseProvider"] = "Sqlite";

        // Act
        var result = await SetupAsync(harness, new()
        {
            ["requestUrlHost"] = "new.contoso.com",
            ["requestUrlPrefix"] = "new",
            ["databaseProvider"] = "SqlConnection",
            ["connectionString"] = "Server=.;Database=Sites",
            ["tablePrefix"] = "blog",
            ["schema"] = "sites",
        });

        // Assert
        var setup = Assert.Single(harness.Setups);

        Assert.Equal("The tenant tenant1 was setup successfully.", result);
        Assert.Equal("tenant1", setup.ShellSettings.Name);
        Assert.Equal("new.contoso.com", setup.ShellSettings.RequestUrlHost);
        Assert.Equal("new", setup.ShellSettings.RequestUrlPrefix);
        Assert.Equal("SqlConnection", setup.Properties[SetupConstants.DatabaseProvider]);
        Assert.Equal("Server=.;Database=Sites", setup.Properties[SetupConstants.DatabaseConnectionString]);
        Assert.Equal("blog", setup.Properties[SetupConstants.DatabaseTablePrefix]);
        Assert.Equal("sites", setup.Properties[SetupConstants.DatabaseSchema]);
    }

    [Fact]
    public async Task InvokeAsync_WithoutAnAddressOrADatabase_KeepsThoseOfTheTenant()
    {
        // Arrange
        var harness = new TenantToolHarness();
        var tenant = harness.AddTenant("tenant1", prefix: "blog", running: false);

        tenant["DatabaseProvider"] = "SqlConnection";
        tenant["ConnectionString"] = "Server=.;Database=Sites";
        tenant["TablePrefix"] = "blog";

        // Act
        var result = await SetupAsync(harness, []);

        // Assert
        var setup = Assert.Single(harness.Setups);

        Assert.Equal("The tenant tenant1 was setup successfully.", result);
        Assert.Equal("blog", setup.ShellSettings.RequestUrlPrefix);
        Assert.Equal("SqlConnection", setup.Properties[SetupConstants.DatabaseProvider]);
        Assert.Equal("Server=.;Database=Sites", setup.Properties[SetupConstants.DatabaseConnectionString]);
        Assert.Equal("blog", setup.Properties[SetupConstants.DatabaseTablePrefix]);
    }

    [Theory]
    [InlineData("requestUrlPrefix", "shop", "A tenant with the same host and prefix already exists.")]
    [InlineData("requestUrlPrefix", "a/b", "cannot contain more than one segment")]
    [InlineData("tablePrefix", "x; DROP TABLE Users", "The table prefix can hold")]
    [InlineData("databaseProvider", "Oracle", "The database provider is not supported.")]
    [InlineData("connectionString", "", "The connection string is required")]
    public async Task InvokeAsync_WithASettingTheAdminPageRefuses_SetsUpNothingAndChangesNothing(string argument, string value, string expected)
    {
        // Arrange
        var harness = new TenantToolHarness();
        var tenant = harness.AddTenant("tenant1", prefix: "blog", running: false);

        harness.AddTenant("shop", prefix: "shop");

        // Act
        var result = await SetupAsync(harness, new()
        {
            ["description"] = "Changed",
            ["databaseProvider"] = "SqlConnection",
            ["connectionString"] = "Server=.;Database=Sites",
            [argument] = value,
        });

        // Assert
        Assert.StartsWith("The tenant was not set up.", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(harness.Setups);
        VerifyUnchanged(tenant);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvokeAsync_WhenTheSetupFails_LeavesTheTenantAsItWas(bool throws)
    {
        // Arrange
        var stateDuringSetup = default(TenantState);
        var harness = new TenantToolHarness();
        var tenant = harness.AddTenant("tenant1", prefix: "blog", running: false);

        harness.OnSetup = context =>
        {
            stateDuringSetup = tenant.State;

            if (throws)
            {
                throw new InvalidOperationException("The database went away.");
            }

            context.Errors["DatabaseProvider"] = "The database went away.";
        };

        var arguments = new Dictionary<string, object>
        {
            ["requestUrlPrefix"] = "new",
            ["databaseProvider"] = "SqlConnection",
            ["connectionString"] = "Server=.;Database=Sites",
            ["description"] = "Changed",
            ["category"] = "Changed",
        };

        // Act
        if (throws)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => SetupAsync(harness, arguments));
        }
        else
        {
            Assert.Contains("The database went away.", await SetupAsync(harness, arguments), StringComparison.Ordinal);
        }

        // Assert
        Assert.Equal(TenantState.Initializing, stateDuringSetup);
        VerifyUnchanged(tenant);
    }

    private static void VerifyUnchanged(ShellSettings tenant)
    {
        Assert.Equal(TenantState.Uninitialized, tenant.State);
        Assert.Equal("blog", tenant.RequestUrlPrefix);
        Assert.Null(tenant["DatabaseProvider"]);
        Assert.Null(tenant["ConnectionString"]);
        Assert.Null(tenant["TablePrefix"]);
        Assert.Null(tenant["RecipeName"]);
        Assert.Null(tenant["Description"]);
        Assert.Null(tenant["Category"]);
    }

    private static async Task<string> SetupAsync(TenantToolHarness harness, Dictionary<string, object> arguments)
    {
        await using var services = harness.Build();

        arguments.TryAdd("name", "tenant1");
        arguments.TryAdd("username", "admin");
        arguments.TryAdd("email", "admin@example.com");
        arguments.TryAdd("password", "Password1!");
        arguments.TryAdd("recipeName", "Blog");

        return await AgentToolTestContext.InvokeAsync(new SetupTenantTool(), services, arguments);
    }
}
