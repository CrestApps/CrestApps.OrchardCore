using System.Net;
using System.Net.Sockets;
using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Relational;
using CrestApps.OrchardCore.DataConnectors.SqlServer;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.DataSources;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tests.DataConnectors;

public sealed class SqlServerDataConnectorTests
{
    [Fact]
    public void BuildConnectionString_ForASqlLogin_TakesThePasswordFromTheSecretOnly()
    {
        // Arrange
        var settings = new SqlServerConnectionSettings
        {
            Server = "sql.example.com,1433",
            Database = "Sales",
            UserName = "reader",
            ReadOnlyIntent = true,
        };

        // Act
        var builder = SqlServerDataConnector.BuildConnectionString(settings, "p@ss;word", allowHostIdentity: false);

        // Assert
        Assert.Equal("sql.example.com,1433", builder.DataSource);
        Assert.Equal("Sales", builder.InitialCatalog);
        Assert.Equal("reader", builder.UserID);
        Assert.Equal("p@ss;word", builder.Password);
        Assert.Equal(ApplicationIntent.ReadOnly, builder.ApplicationIntent);
        Assert.Equal(SqlConnectionEncryptOption.Mandatory, builder.Encrypt);
        Assert.False(builder.PersistSecurityInfo);
    }

    [Fact]
    public void BuildConnectionString_ForTheSiteWindowsAccount_SendsNoPassword()
    {
        // Act
        var builder = SqlServerDataConnector.BuildConnectionString(new SqlServerConnectionSettings { Server = "db", Database = "x", Authentication = SqlServerAuthenticationType.Integrated }, "ignored", allowHostIdentity: true);

        // Assert
        Assert.True(builder.IntegratedSecurity);
        Assert.Equal(string.Empty, builder.Password);
    }

    [Fact]
    public void BuildConnectionString_ForAManagedIdentity_UsesEntra()
    {
        // Act
        var builder = SqlServerDataConnector.BuildConnectionString(new SqlServerConnectionSettings { Server = "db", Database = "x", Authentication = SqlServerAuthenticationType.EntraManagedIdentity }, null, allowHostIdentity: true);

        // Assert
        Assert.Equal(SqlAuthenticationMethod.ActiveDirectoryManagedIdentity, builder.Authentication);
    }

    [Fact]
    public void BuildConnectionString_WithoutAServer_Fails()
    {
        Assert.Throws<DataConnectorException>(() => SqlServerDataConnector.BuildConnectionString(new SqlServerConnectionSettings(), null, allowHostIdentity: true));
    }

    [Theory]
    [InlineData("tcp:sql.example.com,1433", "sql.example.com")]
    [InlineData("db01\\SQLEXPRESS", "db01")]
    [InlineData("(localdb)\\MSSQLLocalDB", "localhost")]
    [InlineData(".", "localhost")]
    [InlineData("10.0.0.4", "10.0.0.4")]
    public void GetHost_ReadsTheHostTheNetworkRuleChecks(string server, string expected)
    {
        Assert.Equal(expected, SqlServerDataConnector.GetHost(server));
    }

    [Fact]
    public async Task TestAsync_WhenTheServerRefusesTheConnection_LogsTheServersMessageOnce()
    {
        // Arrange: nothing listens on the port.
        var logger = new RecordingLogger<SqlServerDataConnector>();
        var connector = new SqlServerDataConnector(
            Options.Create(new DataConnectorNetworkOptions { AllowedHosts = ["127.0.0.1"] }),
            new ShellSettings { Name = ShellSettings.DefaultShellName },
            Options.Create(new SqlServerHostIdentityOptions()),
            logger);
        var connection = DataConnectorTestData.Connection();
        connection.Put(new SqlServerConnectionSettings { Server = $"127.0.0.1,{UnusedPort()}", Database = "Sales", UserName = "reader", ConnectTimeoutSeconds = 2 });
        var secrets = new FakeSecrets(new Dictionary<string, string> { [SqlServerDataConnector.PasswordSecret] = "p@ss;word" });

        // Act
        var result = await connector.TestAsync(new DataConnectorContext(connection, secrets), TestContext.Current.CancellationToken);

        // Assert: the page sends the reader to the log, so the log has to say why, without the password.
        Assert.False(result.Succeeded);
        Assert.Contains("See the site's log", result.Message, StringComparison.Ordinal);
        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.DoesNotContain("p@ss;word", entry.Message, StringComparison.Ordinal);
        Assert.IsType<SqlException>(Assert.Single(logger.Exceptions));
    }

    [Fact]
    public async Task OpenConnection_ToLocalDb_IsRefusedUnlessTheConfigurationAllowsTheSiteNetwork()
    {
        // Arrange
        var connector = new SqlServerDataConnector(Options.Create(new DataConnectorNetworkOptions()), new ShellSettings { Name = ShellSettings.DefaultShellName }, Options.Create(new SqlServerHostIdentityOptions()));
        var connection = DataConnectorTestData.Connection(SqlServerDataConnector.Name);
        connection.Put(new SqlServerConnectionSettings { Server = "(localdb)\\MSSQLLocalDB", Database = "master", Authentication = SqlServerAuthenticationType.Integrated });

        // Act
        var result = await ((IDataConnector)connector).TestAsync(new DataConnectorContext(connection, new FakeSecrets()), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains("site's own network", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildRead_QuotesIdentifiers_BindsValues_AndLimitsWithTop()
    {
        // Arrange
        var connector = new SqlServerDataConnector(Options.Create(new DataConnectorNetworkOptions()), new ShellSettings { Name = ShellSettings.DefaultShellName }, Options.Create(new SqlServerHostIdentityOptions()));
        var dataSet = DataConnectorTestData.DataSet();
        dataSet.Resource = "sales.Order]Lines";

        var context = new DataConnectorReadContext(DataConnectorTestData.Connection(), new FakeSecrets(), dataSet) { MaxRows = 10 };
        context.Fields.Add("id");
        context.Fields.Add("name");
        context.Conditions.Add(new DataCondition { Field = "id", Operator = DataFilterOperator.In, Values = [1L, 2L] });
        context.Conditions.Add(new DataCondition { Field = "name", Operator = DataFilterOperator.Equals, Values = ["x'; DROP TABLE y; --"] });
        context.WatermarkField = "modified";
        context.Watermark = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        using var command = new SqlCommand();

        // Act
        var sql = connector.BuildRead(context, new RelationalDataSetSettings(), command);

        // Assert
        Assert.Equal("SELECT TOP (10) [id], [name] FROM [sales].[Order]]Lines] WHERE [id] IN (@p0, @p1) AND [modified] > @p2", sql);
        Assert.Equal(3, command.Parameters.Count);
        Assert.DoesNotContain("DROP", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildRead_WithACustomQuery_WrapsItAsADerivedTable()
    {
        // Arrange
        var connector = new SqlServerDataConnector(Options.Create(new DataConnectorNetworkOptions()), new ShellSettings { Name = ShellSettings.DefaultShellName }, Options.Create(new SqlServerHostIdentityOptions()));
        var context = new DataConnectorReadContext(DataConnectorTestData.Connection(), new FakeSecrets(), DataConnectorTestData.DataSet());

        using var command = new SqlCommand();

        // Act
        var sql = connector.BuildRead(context, new RelationalDataSetSettings { Query = "SELECT a FROM b" }, command);

        // Assert
        Assert.Equal("SELECT * FROM (SELECT a FROM b) [q]", sql);
    }

    /// <summary>
    /// SEC-A8: the host-identity modes sign in to SQL Server as the host process (its Windows account, its managed
    /// identity, its default Entra credential). A tenant's administrator could name the host's own database server and
    /// read other tenants' tables, so those modes work only on the default tenant unless the host allows them.
    /// </summary>
    [Theory]
    [InlineData(SqlServerAuthenticationType.Integrated)]
    [InlineData(SqlServerAuthenticationType.EntraManagedIdentity)]
    [InlineData(SqlServerAuthenticationType.EntraDefault)]
    public void BuildConnectionString_AHostIdentityModeWhenNotAllowed_Fails(SqlServerAuthenticationType authentication)
    {
        var settings = new SqlServerConnectionSettings { Server = "db", Database = "x", Authentication = authentication };

        Assert.Throws<DataConnectorException>(() => SqlServerDataConnector.BuildConnectionString(settings, null, allowHostIdentity: false));
    }

    [Theory]
    [InlineData("Customer1", false, false)]
    [InlineData("Customer1", true, true)]
    [InlineData("Default", false, true)]
    public void IsHostIdentityAllowed_DependsOnTheTenantAndTheHostOption(string tenant, bool optionSet, bool expected)
    {
        var allowed = SqlServerHostIdentity.IsAllowed(new ShellSettings { Name = tenant }, new SqlServerHostIdentityOptions { AllowHostIdentity = optionSet });

        Assert.Equal(expected, allowed);
    }

    [Fact]
    public void BuildConnectionString_ASqlLoginOnAnyTenant_Works()
    {
        var builder = SqlServerDataConnector.BuildConnectionString(new SqlServerConnectionSettings { Server = "db", Database = "x", UserName = "reader" }, "pw", allowHostIdentity: false);

        Assert.Equal("reader", builder.UserID);
    }

    private static int UnusedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
