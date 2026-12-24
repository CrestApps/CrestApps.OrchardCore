using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.A2A;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.A2A.Drivers;
using CrestApps.OrchardCore.AI.A2A.ViewModels;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Secrets;
using A2AConstants = CrestApps.Core.AI.A2A.A2AConstants;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// The pages of the SSE MCP and A2A connections ask for a stored credential again when the connection is pointed at another
/// server, because it was entered for the first one.
/// </summary>
public sealed class RemoteConnectionEditorTests
{
    private const string Endpoint = "https://remote.example.com/api";
    private const string TokenEndpoint = "https://login.example.com/token";
    private const string SecretName = "Remote.Credential";

    private readonly EphemeralDataProtectionProvider _dataProtectionProvider = new();

    public static TheoryData<string, ClientAuthenticationType, string> Credentials
    {
        get
        {
            var data = new TheoryData<string, ClientAuthenticationType, string>();

            foreach (var kind in new[] { "mcp", "a2a" })
            {
                data.Add(kind, ClientAuthenticationType.ApiKey, "ApiKey");
                data.Add(kind, ClientAuthenticationType.Basic, "BasicPassword");
                data.Add(kind, ClientAuthenticationType.OAuth2ClientCredentials, "OAuth2ClientSecret");
                data.Add(kind, ClientAuthenticationType.OAuth2PrivateKeyJwt, "OAuth2PrivateKey");
                data.Add(kind, ClientAuthenticationType.OAuth2Mtls, "OAuth2ClientCertificate");
                data.Add(kind, ClientAuthenticationType.OAuth2Mtls, "OAuth2ClientCertificatePassword");
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Credentials))]
    public async Task Update_AnotherEndpointWithoutTheCredential_IsRefusedAndChangesNothing(string kind, ClientAuthenticationType type, string credential)
    {
        var editor = Create(kind, type);

        await editor.UpdateAsync(type, "https://other.example.com/api", TokenEndpoint);

        Assert.StartsWith("The endpoint is on another server now. Enter '", editor.ErrorOf(credential), StringComparison.Ordinal);
        Assert.Equal(Endpoint, editor.StoredEndpoint);
        Assert.Equal("stored", editor.Read(credential));
    }

    [Theory]
    [MemberData(nameof(Credentials))]
    public async Task Update_AnotherTokenEndpointWithoutTheCredential_IsRefusedForOAuthOnly(string kind, ClientAuthenticationType type, string credential)
    {
        var editor = Create(kind, type);

        await editor.UpdateAsync(type, Endpoint, "https://other.example.com/token");

        if (credential.StartsWith("OAuth2", StringComparison.Ordinal))
        {
            Assert.Contains("The token endpoint is on another server now.", editor.ErrorOf(credential), StringComparison.Ordinal);
            Assert.Equal(TokenEndpoint, editor.Metadata.OAuth2TokenEndpoint);
        }
        else
        {
            Assert.True(editor.IsValid);
        }

        Assert.Equal("stored", editor.Read(credential));
    }

    [Theory]
    [MemberData(nameof(Credentials))]
    public async Task Update_AnotherPathOnTheSameServer_KeepsTheCredential(string kind, ClientAuthenticationType type, string credential)
    {
        var editor = Create(kind, type);

        await editor.UpdateAsync(type, "https://REMOTE.example.com/v2", "https://login.example.com:443/v2/token");

        Assert.True(editor.IsValid);
        Assert.Equal("https://remote.example.com/v2", editor.StoredEndpoint, ignoreCase: true);
        Assert.Equal("stored", editor.Read(credential));
    }

    [Theory]
    [InlineData("mcp", "http://remote.example.com/api")]
    [InlineData("a2a", "http://remote.example.com/api")]
    [InlineData("mcp", "https://remote.example.com:8443/api")]
    [InlineData("a2a", "https://remote.example.com:8443/api")]
    public async Task Update_AnotherSchemeOrPort_IsRefused(string kind, string endpoint)
    {
        var editor = Create(kind, ClientAuthenticationType.ApiKey);

        await editor.UpdateAsync(ClientAuthenticationType.ApiKey, endpoint, tokenEndpoint: null);

        Assert.NotNull(editor.ErrorOf("ApiKey"));
        Assert.Equal(Endpoint, editor.StoredEndpoint);
    }

    [Theory]
    [InlineData("mcp")]
    [InlineData("a2a")]
    public async Task Update_AnotherEndpointWithItsCredential_StoresBoth(string kind)
    {
        var editor = Create(kind, ClientAuthenticationType.ApiKey);

        await editor.UpdateAsync(ClientAuthenticationType.ApiKey, "https://other.example.com/api", null, model => model.ApiKey = new SecretInputViewModel { Value = "new" });

        Assert.True(editor.IsValid);
        Assert.Equal("https://other.example.com/api", editor.StoredEndpoint);
        Assert.Equal("new", editor.Read("ApiKey"));
    }

    [Theory]
    [InlineData("mcp")]
    [InlineData("a2a")]
    public async Task Update_AnotherEndpointWithAnonymousAccess_RemovesTheCredential(string kind)
    {
        var editor = Create(kind, ClientAuthenticationType.ApiKey);

        await editor.UpdateAsync(ClientAuthenticationType.Anonymous, "https://other.example.com/api", null);

        Assert.True(editor.IsValid);
        Assert.Equal("https://other.example.com/api", editor.StoredEndpoint);
        Assert.Null(editor.Metadata.ApiKey);
    }

    // The new certificate may have no password, so the old one can be removed.
    [Theory]
    [InlineData("mcp", true)]
    [InlineData("a2a", true)]
    [InlineData("mcp", false)]
    [InlineData("a2a", false)]
    public async Task Update_AnotherEndpointWithANewCertificate_AsksForItsPasswordOrToRemoveIt(string kind, bool remove)
    {
        var editor = Create(kind, ClientAuthenticationType.OAuth2Mtls);

        await editor.UpdateAsync(ClientAuthenticationType.OAuth2Mtls, "https://other.example.com/api", TokenEndpoint, model =>
        {
            model.OAuth2ClientCertificate = new SecretInputViewModel { Value = "new" };
            model.RemoveOAuth2ClientCertificatePassword = remove;
        });

        Assert.Equal(remove, editor.IsValid);
        Assert.Equal(remove ? "new" : "stored", editor.Read("OAuth2ClientCertificate"));
        Assert.Equal(remove ? null : "stored", editor.Read("OAuth2ClientCertificatePassword"));

        if (!remove)
        {
            Assert.EndsWith("or remove the saved one.", editor.ErrorOf("OAuth2ClientCertificatePassword"), StringComparison.Ordinal);
        }
    }

    // The page posts the name of the secret it already uses, which takes no permission while the server stays the same.
    [Theory]
    [InlineData("mcp", Endpoint, false, true)]
    [InlineData("a2a", Endpoint, false, true)]
    [InlineData("mcp", "https://other.example.com/api", false, false)]
    [InlineData("a2a", "https://other.example.com/api", false, false)]
    [InlineData("mcp", "https://other.example.com/api", true, true)]
    [InlineData("a2a", "https://other.example.com/api", true, true)]
    public async Task Update_KeepingASecretForAnotherServer_TakesTheViewSecretsPermission(string kind, string endpoint, bool canViewSecrets, bool saved)
    {
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync(SecretName, new TextSecret { Text = "from-secret" });
        var editor = new Editor(kind, SecretServices.Create(_dataProtectionProvider, secrets, canViewSecrets), _dataProtectionProvider);
        editor.Store(ClientAuthenticationType.ApiKey, protect: false);
        editor.Connection.SetSecretName("ApiKey", SecretName);

        await editor.UpdateAsync(ClientAuthenticationType.ApiKey, endpoint, null, model => model.ApiKey = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = SecretName });

        Assert.Equal(saved, editor.IsValid);
        Assert.Equal(saved ? endpoint : Endpoint, editor.StoredEndpoint);
        Assert.Equal(SecretName, editor.Connection.GetStoredSecret("ApiKey", null).SecretName);

        if (!saved)
        {
            Assert.Contains("View secrets", editor.ErrorOf("ApiKey"), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("mcp", "")]
    [InlineData("a2a", "")]
    [InlineData("mcp", "not an address")]
    [InlineData("a2a", "not an address")]
    public async Task Update_AnEndpointThatIsNotValid_OnlyReportsTheEndpoint(string kind, string endpoint)
    {
        var editor = Create(kind, ClientAuthenticationType.ApiKey);

        await editor.UpdateAsync(ClientAuthenticationType.ApiKey, endpoint, null);

        Assert.NotNull(editor.ErrorOf("Endpoint"));
        Assert.Null(editor.ErrorOf("ApiKey"));
        Assert.Equal(Endpoint, editor.StoredEndpoint);
        Assert.Equal("stored", editor.Read("ApiKey"));
    }

    // An import can clear the address and leave a credential behind, whose server is then unknown.
    [Theory]
    [InlineData("mcp")]
    [InlineData("a2a")]
    public async Task Update_ACredentialWithoutAnAddress_IsAskedForAgain(string kind)
    {
        var editor = new Editor(kind, SecretServices.Create(_dataProtectionProvider), _dataProtectionProvider);
        editor.Store(ClientAuthenticationType.ApiKey, protect: true, endpoint: null);

        await editor.UpdateAsync(ClientAuthenticationType.ApiKey, "https://other.example.com/api", null);

        Assert.NotNull(editor.ErrorOf("ApiKey"));
    }

    private Editor Create(string kind, ClientAuthenticationType type)
    {
        var editor = new Editor(kind, SecretServices.Create(_dataProtectionProvider), _dataProtectionProvider);
        editor.Store(type, protect: true);

        return editor;
    }

    private sealed class Editor
    {
        private readonly bool _isMcp;
        private readonly IServiceProvider _services;
        private readonly IDataProtector _protector;
        private FakeUpdateModel _updater;

        public Editor(string kind, IServiceProvider services, IDataProtectionProvider dataProtectionProvider)
        {
            _isMcp = kind == "mcp";
            _services = services;
            _protector = dataProtectionProvider.CreateProtector(_isMcp ? McpConstants.DataProtectionPurpose : A2AConstants.DataProtectionPurpose);
            Connection = _isMcp ? new McpConnection { Source = McpConstants.TransportTypes.Sse } : new A2AConnection();
        }

        public ExtensibleEntity Connection { get; }

        public bool IsValid => _updater.ModelState.IsValid;

        public IConnectionAuthMetadata Metadata
            => _isMcp ? Connection.GetOrCreate<SseMcpConnectionMetadata>() : Connection.GetOrCreate<A2AConnectionMetadata>();

        public string StoredEndpoint
            => _isMcp ? Connection.GetOrCreate<SseMcpConnectionMetadata>().Endpoint?.ToString() : ((A2AConnection)Connection).Endpoint;

        public void Store(ClientAuthenticationType type, bool protect, string endpoint = Endpoint)
        {
            var settings = new JsonObject { [nameof(IConnectionAuthMetadata.AuthenticationType)] = (int)type };

            switch (type)
            {
                case ClientAuthenticationType.ApiKey when protect:
                    settings[nameof(IConnectionAuthMetadata.ApiKey)] = _protector.Protect("stored");
                    break;
                case ClientAuthenticationType.Basic:
                    settings[nameof(IConnectionAuthMetadata.BasicPassword)] = _protector.Protect("stored");
                    break;
                case ClientAuthenticationType.OAuth2ClientCredentials:
                    settings[nameof(IConnectionAuthMetadata.OAuth2ClientSecret)] = _protector.Protect("stored");
                    break;
                case ClientAuthenticationType.OAuth2PrivateKeyJwt:
                    settings[nameof(IConnectionAuthMetadata.OAuth2PrivateKey)] = _protector.Protect("stored");
                    break;
                case ClientAuthenticationType.OAuth2Mtls:
                    settings[nameof(IConnectionAuthMetadata.OAuth2ClientCertificate)] = _protector.Protect("stored");
                    settings[nameof(IConnectionAuthMetadata.OAuth2ClientCertificatePassword)] = _protector.Protect("stored");
                    break;
            }

            if (type is not (ClientAuthenticationType.ApiKey or ClientAuthenticationType.Basic))
            {
                settings[nameof(IConnectionAuthMetadata.OAuth2TokenEndpoint)] = TokenEndpoint;
            }

            if (_isMcp)
            {
                var metadata = settings.Deserialize<SseMcpConnectionMetadata>();
                metadata.Endpoint = endpoint is null ? null : new Uri(endpoint);
                Connection.Put(metadata);
            }
            else
            {
                ((A2AConnection)Connection).Endpoint = endpoint;
                Connection.Put(settings.Deserialize<A2AConnectionMetadata>());
            }
        }

        public async Task UpdateAsync(ClientAuthenticationType type, string endpoint, string tokenEndpoint, Action<ConnectionAuthFieldsViewModel> post = null)
        {
            ConnectionAuthFieldsViewModel model = _isMcp
                ? new SseConnectionFieldsViewModel { Endpoint = endpoint }
                : new A2AConnectionFieldsViewModel { DisplayText = "Remote", Endpoint = endpoint };

            model.AuthenticationType = type;
            model.BasicUsername = "reader";
            model.OAuth2ClientId = "client";
            model.OAuth2TokenEndpoint = tokenEndpoint;
            post?.Invoke(model);

            _updater = new FakeUpdateModel(model);
            var context = new UpdateEditorContext(null, string.Empty, false, string.Empty, null, null, _updater);

            if (_isMcp)
            {
                await new SseMcpConnectionDisplayDriver(_services, new PassThroughStringLocalizer<SseMcpConnectionDisplayDriver>()).UpdateAsync((McpConnection)Connection, context);
            }
            else
            {
                await new A2AConnectionDisplayDriver(_services, new PassThroughStringLocalizer<A2AConnectionDisplayDriver>()).UpdateAsync((A2AConnection)Connection, context);
            }
        }

        // The key has the prefix of the driver, when it has one.
        public string ErrorOf(string field)
            => _updater.ModelState.FirstOrDefault(entry => entry.Key == field || entry.Key.EndsWith("." + field, StringComparison.Ordinal)).Value?.Errors.FirstOrDefault()?.ErrorMessage;

        public string Read(string credential)
        {
            var value = (string)typeof(IConnectionAuthMetadata).GetProperty(credential).GetValue(Metadata);

            return string.IsNullOrEmpty(value) ? null : _protector.Unprotect(value);
        }
    }
}
