using CrestApps.OrchardCore.AI.Agent.Tenants;
using OrchardCore.Data;

namespace CrestApps.OrchardCore.Tests.Agent.Tenants;

/// <summary>
/// The tool creates a tenant with the checks of the Tenants admin page: it never takes the address of another tenant, and
/// it saves nothing when a setting is wrong.
/// </summary>
public sealed class CreateTenantToolTests
{
    [Theory]
    [InlineData(null, "shop")]
    [InlineData(null, "SHOP")]
    [InlineData("www.contoso.com", null)]
    [InlineData("new.contoso.com, WWW.contoso.com", null)]
    [InlineData("fabrikam.com", "store")]
    public async Task InvokeAsync_WithTheHostAndPrefixOfAnotherTenant_CreatesNothing(string host, string prefix)
    {
        // Arrange
        var harness = new TenantToolHarness();

        harness.AddTenant("Shop", prefix: "shop");
        harness.AddTenant("Contoso", host: "www.contoso.com contoso.com");
        harness.AddTenant("Store", host: "fabrikam.com", prefix: "store");

        // Act
        var result = await CreateAsync(harness, new()
        {
            ["requestUrlHost"] = host,
            ["requestUrlPrefix"] = prefix,
        });

        // Assert
        Assert.StartsWith("The tenant was not created.", result, StringComparison.Ordinal);
        Assert.Contains("A tenant with the same host and prefix already exists.", result, StringComparison.Ordinal);
        Assert.Empty(harness.Saved);
    }

    [Theory]
    [InlineData("www.contoso.com", "blog")]
    [InlineData("other.contoso.com", null)]
    [InlineData(null, "blog")]
    public async Task InvokeAsync_WithAnAddressNoTenantHas_CreatesTheTenant(string host, string prefix)
    {
        // Arrange
        var harness = new TenantToolHarness();

        harness.AddTenant("Contoso", host: "www.contoso.com");

        // Act
        var result = await CreateAsync(harness, new()
        {
            ["requestUrlHost"] = host,
            ["requestUrlPrefix"] = prefix,
        });

        // Assert
        var saved = Assert.Single(harness.Saved);

        Assert.Equal("The tenant tenant1 was created successfully.", result);
        Assert.Equal("tenant1", saved["Name"]);
        Assert.Equal(host ?? string.Empty, saved["RequestUrlHost"] ?? string.Empty);
        Assert.Equal(prefix ?? string.Empty, saved["RequestUrlPrefix"] ?? string.Empty);
        Assert.Equal("Sqlite", saved["DatabaseProvider"]);
        Assert.Equal("Blog", saved["RecipeName"]);
        Assert.False(string.IsNullOrEmpty(saved["Secret"]));
    }

    [Theory]
    [InlineData("name", "my tenant", "The tenant name is invalid.")]
    [InlineData("name", "../other", "The tenant name is invalid.")]
    [InlineData("name", "shop", "A tenant with the same name already exists.")]
    [InlineData("requestUrlPrefix", "a/b", "cannot contain more than one segment")]
    [InlineData("requestUrlPrefix", "", "requestUrlHost or requestUrlPrefix argument must be provided")]
    [InlineData("tablePrefix", "x; DROP TABLE Users", "The table prefix can hold")]
    [InlineData("tablePrefix", "1st", "The table prefix can hold")]
    [InlineData("schema", "dbo].[x", "The schema can hold")]
    [InlineData("databaseProvider", "Oracle", "The database provider is not supported.")]
    [InlineData("databaseProvider", "Sql Server", "The database provider is not supported.")]
    public async Task InvokeAsync_WithASettingTheAdminPageRefuses_CreatesNothing(string argument, string value, string expected)
    {
        // Arrange
        var harness = new TenantToolHarness();

        harness.AddTenant("shop", prefix: "shop");

        // Act
        var result = await CreateAsync(harness, new()
        {
            ["requestUrlPrefix"] = "blog",
            ["databaseProvider"] = "SqlConnection",
            ["connectionString"] = "Server=.;Database=Sites",
            [argument] = value,
        });

        // Assert
        Assert.StartsWith("The tenant was not created.", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(harness.Saved);
    }

    [Fact]
    public async Task InvokeAsync_WithADatabaseOfItsOwn_StoresTheProviderByItsValue()
    {
        // Arrange
        var harness = new TenantToolHarness();

        // Act
        await CreateAsync(harness, new()
        {
            ["requestUrlPrefix"] = "blog",
            ["databaseProvider"] = "SqlConnection",
            ["connectionString"] = "Server=.;Database=Sites",
            ["tablePrefix"] = "blog_1",
            ["schema"] = "sites",
        });

        // Assert
        var saved = Assert.Single(harness.Saved);

        Assert.Equal("SqlConnection", saved["DatabaseProvider"]);
        Assert.Equal("Server=.;Database=Sites", saved["ConnectionString"]);
        Assert.Equal("blog_1", saved["TablePrefix"]);
        Assert.Equal("sites", saved["Schema"]);
    }

    [Theory]
    [InlineData(DbConnectionValidatorResult.DocumentTableFound, "already in use")]
    [InlineData(DbConnectionValidatorResult.InvalidConnection, "The connection string is invalid")]
    public async Task InvokeAsync_WithADatabaseThatCannotBeUsed_CreatesNothing(DbConnectionValidatorResult connectionResult, string expected)
    {
        // Arrange
        var harness = new TenantToolHarness
        {
            ConnectionResult = connectionResult,
        };

        // Act
        var result = await CreateAsync(harness, new()
        {
            ["requestUrlPrefix"] = "blog",
            ["databaseProvider"] = "Postgres",
            ["connectionString"] = "Host=.;Database=sites",
        });

        // Assert
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(harness.Saved);
    }

    [Theory]
    [InlineData("Tenants:RequireTablePrefix", "true", "A table prefix is required.")]
    [InlineData("OrchardCore_Tenants:RequireTablePrefix", "true", "A table prefix is required.")]
    [InlineData("Tenants:TablePrefixPattern", "{{ ShellSettings.Name }}", "Use the Tenants admin page.")]
    public async Task InvokeAsync_WhenTheSiteHasARuleForTablePrefixes_FollowsIt(string key, string value, string expected)
    {
        // Arrange
        var harness = new TenantToolHarness();

        harness.Configuration[key] = value;

        // Act
        var result = await CreateAsync(harness, new()
        {
            ["requestUrlPrefix"] = "blog",
            ["databaseProvider"] = "SqlConnection",
            ["connectionString"] = "Server=.;Database=Sites",
        });

        // Assert
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(harness.Saved);
    }

    private static async Task<string> CreateAsync(TenantToolHarness harness, Dictionary<string, object> arguments)
    {
        await using var services = harness.Build();

        arguments.TryAdd("name", "tenant1");
        arguments.TryAdd("recipeName", "Blog");

        return await AgentToolTestContext.InvokeAsync(new CreateTenantTool(), services, arguments);
    }
}
