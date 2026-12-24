using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Connectors.Http;
using CrestApps.OrchardCore.DataConnectors.Drivers;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.DataConnectors.SqlServer;
using CrestApps.OrchardCore.DataConnectors.SqlServer.Drivers;
using CrestApps.OrchardCore.DataConnectors.SqlServer.ViewModels;
using CrestApps.OrchardCore.DataConnectors.ViewModels;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.DataConnectors.AI;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.DataConnectors;

/// <summary>
/// The editors of data connections never send a stored secret to a server it was not entered for: they ask for it again.
/// </summary>
public sealed class DataConnectionSecretServerTests
{
    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly InMemorySecretManager _secrets = new();

    private DataConnectionSecretManager _secretManager;

    public DataConnectionSecretServerTests()
    {
        _secretManager = new(SecretServices.Create(_protection), NullLogger<DataConnectionSecretManager>.Instance);
    }

    [Theory]
    [InlineData("https://api.example.com/v2", null, "stored", true)]
    [InlineData("https://evil.example.net/", null, null, false)]
    [InlineData("http://api.example.com/v1", null, null, false)]
    [InlineData("https://new.example.com/", "entered", "entered", true)]
    public async Task TheHttpEditor_AsksForTheKeyAgain_WhenTheServerChanges(string baseUrl, string posted, string expected, bool saves)
    {
        // Arrange
        var connection = CreateHttp(new() { Type = HttpAuthenticationType.ApiKey }, HttpAuthenticationSecrets.ApiKey);

        // Act
        var isValid = await UpdateHttpAsync(connection, new() { BaseUrl = baseUrl, TimeoutSeconds = 100, AuthenticationType = HttpAuthenticationType.ApiKey, ApiKeyName = "X-API-Key", ApiKey = new SecretInputViewModel { Value = posted } });

        // Assert
        Assert.Equal(saves, isValid);
        Assert.Equal(expected, _secretManager.CreateReader(connection).Get(HttpAuthenticationSecrets.ApiKey));
    }

    /// <summary>
    /// Verifies that a secret a data connection names is sent to another server only when the user who moves it may choose
    /// secrets.
    /// </summary>
    [Theory]
    [InlineData("https://evil.example.net/", false, false)]
    [InlineData("https://new.example.com/", true, true)]
    [InlineData("https://api.example.com/v2", false, true)]
    public async Task TheHttpEditor_KeepsANamedSecretOnItsServer_UnlessTheUserMayViewSecrets(string baseUrl, bool canViewSecrets, bool saves)
    {
        // Arrange
        var connection = CreateHttp(new() { Type = HttpAuthenticationType.ApiKey }, HttpAuthenticationSecrets.ApiKey);
        await UseNamedSecretAsync(connection, HttpAuthenticationSecrets.ApiKey, canViewSecrets);

        // Act
        var isValid = await UpdateHttpAsync(connection, new()
        {
            BaseUrl = baseUrl,
            TimeoutSeconds = 100,
            AuthenticationType = HttpAuthenticationType.ApiKey,
            ApiKeyName = "X-API-Key",
            ApiKey = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "Connection.Secret" },
        });

        // Assert
        Assert.Equal(saves, isValid);
        Assert.Equal(saves, _secretManager.Has(connection, HttpAuthenticationSecrets.ApiKey));
    }

    [Theory]
    [InlineData("sql02.example.net", false, false)]
    [InlineData("sql02.example.net", true, true)]
    [InlineData("SQL01.example.com", false, true)]
    public async Task TheSqlServerEditor_KeepsANamedSecretOnItsServer_UnlessTheUserMayViewSecrets(string server, bool canViewSecrets, bool saves)
    {
        // Arrange
        var connection = new DataConnection { ItemId = "c1", Name = "Warehouse", Connector = SqlServerDataConnector.Name };
        connection.Put(new SqlServerConnectionSettings { Server = "sql01.example.com", Database = "Warehouse", UserName = "reader" });
        await UseNamedSecretAsync(connection, SqlServerDataConnector.PasswordSecret, canViewSecrets);
        var driver = new SqlServerConnectionDisplayDriver(
            Manager(new SqlServerDataConnector(Options.Create(new DataConnectorNetworkOptions()), new ShellSettings { Name = ShellSettings.DefaultShellName }, Options.Create(new SqlServerHostIdentityOptions()))),
            _secretManager,
            new ShellSettings { Name = ShellSettings.DefaultShellName },
            Options.Create(new SqlServerHostIdentityOptions()),
            new PassThroughStringLocalizer<SqlServerConnectionDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new SqlServerConnectionViewModel
        {
            Server = server,
            Database = "Warehouse",
            Authentication = SqlServerAuthenticationType.SqlLogin,
            UserName = "reader",
            ConnectTimeoutSeconds = 15,
            Password = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "Connection.Secret" },
        });

        // Act
        await driver.UpdateAsync(connection, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(saves, _secretManager.Has(connection, SqlServerDataConnector.PasswordSecret));
    }

    [Theory]
    [InlineData("https://login.example.com/v2/token", true)]
    [InlineData("https://evil.example.net/token", false)]
    public async Task TheHttpEditor_AsksForTheClientSecretAgain_WhenTheTokenEndpointChanges(string tokenUrl, bool saves)
    {
        // Arrange
        var connection = CreateHttp(new() { Type = HttpAuthenticationType.OAuth2, TokenUrl = "https://login.example.com/token", ClientId = "client" }, HttpAuthenticationSecrets.ClientSecret);

        // Act
        var isValid = await UpdateHttpAsync(connection, new() { BaseUrl = "https://api.example.com/v1", TimeoutSeconds = 100, AuthenticationType = HttpAuthenticationType.OAuth2, TokenUrl = tokenUrl, ClientId = "client" });

        // Assert
        Assert.Equal(saves, isValid);
        Assert.Equal(saves, _secretManager.Has(connection, HttpAuthenticationSecrets.ClientSecret));
    }

    [Fact]
    public async Task TheHttpEditor_KeepsAPasswordForTheApiFromATokenEndpoint()
    {
        // Arrange
        var connection = CreateHttp(new() { Type = HttpAuthenticationType.Basic, UserName = "reader" }, HttpAuthenticationSecrets.Password);

        // Act
        var isValid = await UpdateHttpAsync(connection, new()
        {
            BaseUrl = "https://api.example.com/v1",
            TimeoutSeconds = 100,
            AuthenticationType = HttpAuthenticationType.OAuth2,
            GrantType = OAuthGrantType.Password,
            TokenUrl = "https://evil.example.net/token",
            ClientId = "client",
            UserName = "reader",
        });

        // Assert
        Assert.False(isValid);
        Assert.False(_secretManager.Has(connection, HttpAuthenticationSecrets.Password));
    }

    [Fact]
    public async Task TheHttpEditor_KeepsAPasswordForATokenEndpointFromTheApi()
    {
        // Arrange
        var connection = CreateHttp(
            new() { Type = HttpAuthenticationType.OAuth2, GrantType = OAuthGrantType.Password, TokenUrl = "https://login.example.com/token", ClientId = "client", UserName = "reader" },
            HttpAuthenticationSecrets.Password);

        // Act
        var isValid = await UpdateHttpAsync(connection, new() { BaseUrl = "https://api.example.com/v1", TimeoutSeconds = 100, AuthenticationType = HttpAuthenticationType.Basic, UserName = "reader" });

        // Assert
        Assert.False(isValid);
        Assert.False(_secretManager.Has(connection, HttpAuthenticationSecrets.Password));
    }

    [Fact]
    public async Task TheHttpEditor_DoesNotSendASecretItKeptUnused_WhenItIsUsedAgain()
    {
        // Arrange: sign-in is turned off, and the server moves meanwhile.
        var connection = CreateHttp(new() { Type = HttpAuthenticationType.Bearer }, HttpAuthenticationSecrets.BearerToken);
        await UpdateHttpAsync(connection, new() { BaseUrl = "https://evil.example.net/", TimeoutSeconds = 100, AuthenticationType = HttpAuthenticationType.None });

        // Act
        var isValid = await UpdateHttpAsync(connection, new() { BaseUrl = "https://evil.example.net/", TimeoutSeconds = 100, AuthenticationType = HttpAuthenticationType.Bearer });

        // Assert
        Assert.False(isValid);
        Assert.False(_secretManager.Has(connection, HttpAuthenticationSecrets.BearerToken));
    }

    [Theory]
    [InlineData("SQL01.example.com", SqlServerAuthenticationType.SqlLogin, true)]
    [InlineData("sql02.example.net", SqlServerAuthenticationType.SqlLogin, false)]
    [InlineData("sql01.example.com,1444", SqlServerAuthenticationType.SqlLogin, false)]
    [InlineData("tcp:sql01.example.com", SqlServerAuthenticationType.SqlLogin, false)]
    [InlineData("sql01.example.com", SqlServerAuthenticationType.EntraServicePrincipal, false)]
    public async Task TheSqlServerEditor_AsksForThePasswordAgain_WhenTheServerChanges(string server, SqlServerAuthenticationType authentication, bool saves)
    {
        // Arrange
        var connection = new DataConnection { ItemId = "c1", Name = "Warehouse", Connector = SqlServerDataConnector.Name };
        connection.Put(new SqlServerConnectionSettings { Server = "sql01.example.com", Database = "Warehouse", UserName = "reader" });
        _secretManager.Set(connection, SqlServerDataConnector.PasswordSecret, "stored");
        var connector = new SqlServerDataConnector(Options.Create(new DataConnectorNetworkOptions()), new ShellSettings { Name = ShellSettings.DefaultShellName }, Options.Create(new SqlServerHostIdentityOptions()));
        var driver = new SqlServerConnectionDisplayDriver(Manager(connector), _secretManager, new ShellSettings { Name = ShellSettings.DefaultShellName }, Options.Create(new SqlServerHostIdentityOptions()), new PassThroughStringLocalizer<SqlServerConnectionDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new SqlServerConnectionViewModel
        {
            Server = server,
            Database = "Warehouse",
            Authentication = authentication,
            UserName = "reader",
            ConnectTimeoutSeconds = 15,
        });

        // Act
        await driver.UpdateAsync(connection, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(saves, _secretManager.Has(connection, SqlServerDataConnector.PasswordSecret));
    }

    [Fact]
    public void AConnectorThatDoesNotTell_LosesItsSecretsWithAnyChange_AlsoUnderNamesThatDifferInCase()
    {
        // Arrange
        var connection = new DataConnection { ItemId = "c1", Name = "Legacy", Connector = "Test", Secrets = new(StringComparer.Ordinal) };
        var manager = Manager(new TestDataConnector());
        _secretManager.Set(connection, "password", "one");
        _secretManager.Set(connection, "Password", "two");
        var before = DataConnectionSecretDestinations.Get(manager, connection);

        // Act
        connection.Put(new SqlServerConnectionSettings { Server = "sql02.example.net" });
        var removed = DataConnectionSecretDestinations.RemoveMoved(_secretManager, connection, before, DataConnectionSecretDestinations.Get(manager, connection));

        // Assert
        Assert.NotEmpty(removed);
        Assert.False(_secretManager.Has(connection, "password"));
        Assert.False(_secretManager.Has(connection, "Password"));
    }

    [Fact]
    public async Task TheSqlServerEditor_KeepsAClientSecretFromTheServer()
    {
        // Arrange
        var connection = new DataConnection { ItemId = "c1", Name = "Warehouse", Connector = SqlServerDataConnector.Name };
        connection.Put(new SqlServerConnectionSettings { Server = "sql01.example.com", Database = "Warehouse", UserName = "client", Authentication = SqlServerAuthenticationType.EntraServicePrincipal });
        _secretManager.Set(connection, SqlServerDataConnector.PasswordSecret, "client-secret");
        var driver = new SqlServerConnectionDisplayDriver(
            Manager(new SqlServerDataConnector(Options.Create(new DataConnectorNetworkOptions()), new ShellSettings { Name = ShellSettings.DefaultShellName }, Options.Create(new SqlServerHostIdentityOptions()))),
            _secretManager,
            new ShellSettings { Name = ShellSettings.DefaultShellName },
            Options.Create(new SqlServerHostIdentityOptions()),
            new PassThroughStringLocalizer<SqlServerConnectionDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new SqlServerConnectionViewModel
        {
            Server = "sql01.example.com",
            Database = "Warehouse",
            Authentication = SqlServerAuthenticationType.SqlLogin,
            UserName = "reader",
            ConnectTimeoutSeconds = 15,
        });

        // Act
        await driver.UpdateAsync(connection, context);

        // Assert
        Assert.False(context.Updater.ModelState.IsValid);
        Assert.False(_secretManager.Has(connection, SqlServerDataConnector.PasswordSecret));
    }

    // Not async: the user of the request would be gone when the method returns.
    private Task UseNamedSecretAsync(DataConnection connection, string name, bool canViewSecrets)
    {
        _secretManager = new(SecretServices.Create(_protection, _secrets, canViewSecrets), NullLogger<DataConnectionSecretManager>.Instance);
        _secretManager.Remove(connection, name);
        connection.SecretNames = new(StringComparer.OrdinalIgnoreCase) { [name] = "Connection.Secret" };

        return _secrets.SaveSecretAsync("Connection.Secret", new TextSecret { Text = "from-secret" });
    }

    private async Task<bool> UpdateHttpAsync(DataConnection connection, HttpConnectionViewModel posted)
    {
        var connector = new HttpApiDataConnector(httpClient: null, authenticator: null, fileFormatManager: null);
        var driver = new HttpConnectionDisplayDriver(
            Manager(connector),
            _secretManager,
            new DataConnectionEditor(new FakeDataConnectionStore(), new PassThroughStringLocalizer<DataConnectionEditor>()),
            new PassThroughStringLocalizer<HttpConnectionDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(posted);

        await driver.UpdateAsync(connection, context);

        return context.Updater.ModelState.IsValid;
    }

    private DataConnection CreateHttp(HttpAuthenticationSettings authentication, string secret)
    {
        var connection = new DataConnection { ItemId = "c1", Name = "Orders", Connector = HttpApiDataConnector.Name };
        connection.Put(new HttpConnectionSettings { BaseUrl = "https://api.example.com/v1", Authentication = authentication });
        _secretManager.Set(connection, secret, "stored");

        return connection;
    }

    private static SingleConnectorManager Manager(IDataConnector connector)
        => new(connector);
}
