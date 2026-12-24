using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Drivers;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// The A2A and SSE MCP connection editors share <see cref="ConnectionAuthDisplayDriverBase{TModel}"/>: only the fields
/// of the chosen authentication type are kept, and a blank secret keeps the stored one.
/// </summary>
public sealed class ConnectionAuthDisplayDriverBaseTests
{
    private const string Purpose = "TestConnectionSecrets";

    private readonly EphemeralDataProtectionProvider _dataProtectionProvider = new();

    [Fact]
    public async Task ApplyAuthFields_WhenTheApiKeyIsLeftBlank_ShouldKeepTheStoredKey()
    {
        // Arrange
        var stored = _dataProtectionProvider.CreateProtector(Purpose).Protect("key");
        var metadata = new A2AConnectionMetadata { AuthenticationType = ClientAuthenticationType.ApiKey, ApiKey = stored };
        var model = new ConnectionAuthFieldsViewModel { AuthenticationType = ClientAuthenticationType.ApiKey, ApiKeyHeaderName = "X-Key" };
        var context = CreateContext();

        // Act
        await new TestDriver<A2AConnection>(SecretServices.Create(_dataProtectionProvider)).ApplyAsync(context, model, new A2AConnection(), metadata);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Equal(stored, metadata.ApiKey);
        Assert.Equal("X-Key", metadata.ApiKeyHeaderName);
    }

    [Fact]
    public async Task ApplyAuthFields_WhenTheTypeChanges_ShouldClearTheOtherSecrets()
    {
        // Arrange
        var metadata = new SseMcpConnectionMetadata
        {
            AuthenticationType = ClientAuthenticationType.ApiKey,
            ApiKey = "stored-key",
            Endpoint = new Uri("https://mcp.example.com/"),
        };
        var model = new ConnectionAuthFieldsViewModel
        {
            AuthenticationType = ClientAuthenticationType.Basic,
            BasicUsername = "admin",
            BasicPassword = new SecretInputViewModel { Value = "password" },
        };
        var context = CreateContext();

        // Act
        await new TestDriver<McpConnection>(SecretServices.Create(_dataProtectionProvider)).ApplyAsync(context, model, new McpConnection(), metadata);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Null(metadata.ApiKey);
        Assert.Equal("admin", metadata.BasicUsername);
        Assert.Equal("password", _dataProtectionProvider.CreateProtector(Purpose).Unprotect(metadata.BasicPassword));
        Assert.Equal(new Uri("https://mcp.example.com/"), metadata.Endpoint);
    }

    [Fact]
    public async Task ApplyAuthFields_WhenARequiredSecretIsMissing_ShouldReportIt()
    {
        // Arrange
        var metadata = new A2AConnectionMetadata();
        var model = new ConnectionAuthFieldsViewModel { AuthenticationType = ClientAuthenticationType.OAuth2ClientCredentials };
        var context = CreateContext();

        // Act
        await new TestDriver<A2AConnection>(SecretServices.Create(_dataProtectionProvider)).ApplyAsync(context, model, new A2AConnection(), metadata);

        // Assert
        Assert.True(context.Updater.ModelState.ContainsKey(nameof(ConnectionAuthFieldsViewModel.OAuth2ClientSecret)));
        Assert.True(context.Updater.ModelState.ContainsKey(nameof(ConnectionAuthFieldsViewModel.OAuth2ClientId)));
        Assert.True(context.Updater.ModelState.ContainsKey(nameof(ConnectionAuthFieldsViewModel.OAuth2TokenEndpoint)));
    }

    [Fact]
    public async Task ApplyAuthFields_WhenASecretIsChosen_StoresItsNameAndTheServerGetsItsValue()
    {
        // Arrange
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync("Mcp.Password", new TextSecret { Text = "from-secret" });
        var services = SecretServices.Create(_dataProtectionProvider, secrets);
        var connection = new McpConnection();
        var metadata = new SseMcpConnectionMetadata
        {
            AuthenticationType = ClientAuthenticationType.Basic,
            BasicPassword = _dataProtectionProvider.CreateProtector(Purpose).Protect("old"),
        };
        var model = new ConnectionAuthFieldsViewModel
        {
            AuthenticationType = ClientAuthenticationType.Basic,
            BasicUsername = "admin",
            BasicPassword = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "Mcp.Password" },
        };
        var context = CreateContext();

        // Act
        await new TestDriver<McpConnection>(services).ApplyAsync(context, model, connection, metadata);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.Null(metadata.BasicPassword);
        Assert.Equal("Mcp.Password", connection.GetStoredSecret(nameof(metadata.BasicPassword), null).SecretName);

        var shown = TestDriver<McpConnection>.Populate(connection, metadata);
        Assert.True(shown.HasBasicPassword);
        Assert.Equal("Mcp.Password", shown.BasicPassword.SecretName);
    }

    // The secret was deleted, so the list posts none, and the password of the certificate is optional.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ApplyAuthFields_AnOptionalSecretThatWasDeleted_CanBeRemoved(bool remove)
    {
        // Arrange
        var connection = new McpConnection();
        connection.SetSecretName(nameof(SseMcpConnectionMetadata.OAuth2ClientCertificatePassword), "Deleted.Password");
        var metadata = new SseMcpConnectionMetadata
        {
            AuthenticationType = ClientAuthenticationType.OAuth2Mtls,
            OAuth2TokenEndpoint = "https://login.example.com/token",
            OAuth2ClientCertificate = _dataProtectionProvider.CreateProtector(Purpose).Protect("certificate"),
        };
        var model = new ConnectionAuthFieldsViewModel
        {
            AuthenticationType = ClientAuthenticationType.OAuth2Mtls,
            OAuth2TokenEndpoint = "https://login.example.com/token",
            OAuth2ClientId = "client",
            OAuth2ClientCertificatePassword = new SecretInputViewModel { Source = SecretInputSource.Secret },
            RemoveOAuth2ClientCertificatePassword = remove,
        };
        var context = CreateContext();

        // Act
        await new TestDriver<McpConnection>(SecretServices.Create(_dataProtectionProvider, new InMemorySecretManager())).ApplyAsync(context, model, connection, metadata);

        // Assert
        Assert.Equal(remove, context.Updater.ModelState.IsValid);
        Assert.Equal(!remove, connection.TryGet<SecretReferences>(out _));
        Assert.NotNull(metadata.OAuth2ClientCertificate);
    }

    // A reference left behind would be used again when someone switches back, without anyone choosing it.
    [Fact]
    public async Task ApplyAuthFields_WhenTheTypeChanges_ShouldDropTheOtherReferences()
    {
        // Arrange
        var connection = new A2AConnection();
        connection.SetSecretName(nameof(A2AConnectionMetadata.ApiKey), "A2A.ApiKey");
        var metadata = new A2AConnectionMetadata { AuthenticationType = ClientAuthenticationType.ApiKey };
        var context = CreateContext();

        // Act
        await new TestDriver<A2AConnection>(SecretServices.Create(_dataProtectionProvider)).ApplyAsync(context, new ConnectionAuthFieldsViewModel(), connection, metadata);

        // Assert
        Assert.True(context.Updater.ModelState.IsValid);
        Assert.False(connection.TryGet<SecretReferences>(out _));
    }

    private static UpdateEditorContext CreateContext()
        => new(null, string.Empty, false, string.Empty, null, null, new FakeUpdateModel(null));

    private sealed class TestDriver<TModel> : ConnectionAuthDisplayDriverBase<TModel>
        where TModel : ExtensibleEntity
    {
        public TestDriver(IServiceProvider serviceProvider)
            : base(serviceProvider, Purpose, new PassThroughLocalizer())
        {
        }

        public Task<bool> ApplyAsync(UpdateEditorContext context, ConnectionAuthFieldsViewModel model, TModel connection, IConnectionAuthMetadata metadata)
            => ApplyAuthFieldsAsync(context, model, connection, metadata, "https://remote.example.com/", "https://remote.example.com/");

        public static ConnectionAuthFieldsViewModel Populate(TModel connection, IConnectionAuthMetadata metadata)
        {
            var model = new ConnectionAuthFieldsViewModel();

            PopulateAuthFields(connection, metadata, model, JsonSerializerOptions.Default);

            return model;
        }
    }

    private sealed class PassThroughLocalizer : IStringLocalizer
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
