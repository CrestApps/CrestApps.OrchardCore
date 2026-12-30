using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.DataConnectors.SqlServer;
using CrestApps.OrchardCore.DataConnectors.SqlServer.Drivers;
using CrestApps.OrchardCore.DataConnectors.SqlServer.ViewModels;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.DataConnectors.AI;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tests.DataConnectors;

/// <summary>
/// The stored password of a SQL Server connection is not sent over a connection that protects it less than the one it was
/// entered for, neither from the editor nor from a recipe, which removes the same secrets.
/// </summary>
public sealed class DataConnectionProtectionTests
{
    private readonly DataConnectionSecretManager _secretManager;
    private readonly SingleConnectorManager _connectorManager = new(new SqlServerDataConnector(Options.Create(new DataConnectorNetworkOptions()), new ShellSettings { Name = ShellSettings.DefaultShellName }, Options.Create(new SqlServerHostIdentityOptions())));

    public DataConnectionProtectionTests()
    {
        _secretManager = new(SecretServices.Create(new EphemeralDataProtectionProvider()), NullLogger<DataConnectionSecretManager>.Instance);
    }

    [Theory]
    [InlineData(true, false, true, false, true)]
    [InlineData(true, false, false, false, false)]
    [InlineData(true, false, true, true, false)]
    [InlineData(true, true, false, true, false)]
    [InlineData(true, true, true, false, true)]
    [InlineData(false, false, true, true, true)]
    [InlineData(false, false, true, false, true)]
    [InlineData(false, false, false, true, true)]
    public async Task TheSqlServerEditor_AsksForThePasswordAgain_WhenTheConnectionIsLessProtected(bool encrypt, bool trust, bool newEncrypt, bool newTrust, bool saves)
    {
        // Arrange
        var connection = CreateConnection(SqlServerAuthenticationType.SqlLogin, encrypt, trust);
        var driver = new SqlServerConnectionDisplayDriver(_connectorManager, _secretManager, new ShellSettings { Name = ShellSettings.DefaultShellName }, Options.Create(new SqlServerHostIdentityOptions()), new PassThroughStringLocalizer<SqlServerConnectionDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new SqlServerConnectionViewModel
        {
            Server = "sql01.example.com",
            Database = "Warehouse",
            Authentication = SqlServerAuthenticationType.SqlLogin,
            UserName = "reader",
            ConnectTimeoutSeconds = 15,
            Encrypt = newEncrypt,
            TrustServerCertificate = newTrust,
        });

        // Act
        await driver.UpdateAsync(connection, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(saves, _secretManager.Has(connection, SqlServerDataConnector.PasswordSecret));
    }

    [Theory]
    [InlineData(SqlServerAuthenticationType.SqlLogin)]
    [InlineData(SqlServerAuthenticationType.EntraServicePrincipal)]
    public void AChangeThatTurnsEncryptionOff_RemovesTheStoredSecret(SqlServerAuthenticationType authentication)
    {
        // Arrange
        var connection = CreateConnection(authentication, encrypt: true, trust: false);
        var before = DataConnectionSecretDestinations.Get(_connectorManager, connection);

        // Act
        connection.Put(CreateSettings(authentication, encrypt: false, trust: false));
        var removed = DataConnectionSecretDestinations.RemoveMoved(_secretManager, connection, before, DataConnectionSecretDestinations.Get(_connectorManager, connection));

        // Assert
        Assert.Equal([SqlServerDataConnector.PasswordSecret], removed);
        Assert.False(_secretManager.Has(connection, SqlServerDataConnector.PasswordSecret));
    }

    private DataConnection CreateConnection(SqlServerAuthenticationType authentication, bool encrypt, bool trust)
    {
        var connection = new DataConnection { ItemId = "c1", Name = "Warehouse", Connector = SqlServerDataConnector.Name };
        connection.Put(CreateSettings(authentication, encrypt, trust));
        _secretManager.Set(connection, SqlServerDataConnector.PasswordSecret, "stored");

        return connection;
    }

    private static SqlServerConnectionSettings CreateSettings(SqlServerAuthenticationType authentication, bool encrypt, bool trust)
        => new()
        {
            Server = "sql01.example.com",
            Database = "Warehouse",
            Authentication = authentication,
            UserName = "reader",
            Encrypt = encrypt,
            TrustServerCertificate = trust,
        };
}
