using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Connectors.Files;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.DataConnectors.ViewModels;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.DataConnectors.AI;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.DataConnectors;

/// <summary>
/// Pins the checks and the mapping the connection editor's drivers moved into <see cref="DataConnectionEditor"/>: a
/// connection's names, an HTTP-based connection's server, authentication and headers, and a media files connection's
/// folder, each problem on its own field.
/// </summary>
public sealed class DataConnectionEditorTests
{
    /// <summary>
    /// A blank name, and a technical name that can't be used, are reported on their own fields.
    /// </summary>
    [Fact]
    public async Task ApplyNamesAsync_MissingNameAndBadTechnicalName_ReportsEachOnItsField()
    {
        // Arrange
        var (editor, _) = Create();
        var connection = new DataConnection { ItemId = "new" };
        var errors = new List<(string Key, string Message)>();

        // Act
        await editor.ApplyNamesAsync(connection, new DataConnectionFieldsViewModel { DisplayText = "", Name = "has space" }, (key, message) => errors.Add((key, message)));

        // Assert
        Assert.Equal(
        [
            (nameof(DataConnectionFieldsViewModel.DisplayText), "The name is required."),
            (nameof(DataConnectionFieldsViewModel.Name), "The technical name must start with a letter and hold only letters, digits and underscores."),
        ], errors);
    }

    /// <summary>
    /// Another connection's technical name is refused, while the connection's own name is accepted again.
    /// </summary>
    [Fact]
    public async Task ApplyNamesAsync_TakenTechnicalName_IsRefusedUnlessItIsTheConnectionsOwn()
    {
        // Arrange
        var (editor, connections) = Create();
        var existing = DataConnectorTestData.Connection();
        connections.Add(existing);
        var takenErrors = new List<(string Key, string Message)>();
        var ownErrors = new List<(string Key, string Message)>();

        // Act
        await editor.ApplyNamesAsync(new DataConnection { ItemId = "new" }, new DataConnectionFieldsViewModel { DisplayText = "Copy", Name = "Source" }, (key, message) => takenErrors.Add((key, message)));
        await editor.ApplyNamesAsync(existing, new DataConnectionFieldsViewModel { DisplayText = "Source", Name = "Source" }, (key, message) => ownErrors.Add((key, message)));

        // Assert
        Assert.Equal([(nameof(DataConnectionFieldsViewModel.Name), "Another connection already has the technical name 'Source'.")], takenErrors);
        Assert.Empty(ownErrors);
    }

    /// <summary>
    /// A valid connection gets the trimmed names and description; without a technical name it takes one from its name,
    /// and a blank description is stored as none.
    /// </summary>
    [Fact]
    public async Task ApplyNamesAsync_ValidNames_AreApplied()
    {
        // Arrange
        var (editor, _) = Create();
        var named = new DataConnection { ItemId = "new1" };
        var derived = new DataConnection { ItemId = "new2", Description = "old" };
        var errors = new List<(string Key, string Message)>();

        // Act
        await editor.ApplyNamesAsync(named, new DataConnectionFieldsViewModel { DisplayText = " CRM ", Name = " Crm ", Description = " The CRM " }, (key, message) => errors.Add((key, message)));
        await editor.ApplyNamesAsync(derived, new DataConnectionFieldsViewModel { DisplayText = "Order system", Description = " " }, (key, message) => errors.Add((key, message)));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("CRM", named.DisplayText);
        Assert.Equal("Crm", named.Name);
        Assert.Equal("The CRM", named.Description);
        Assert.Equal("Order_system", derived.Name);
        Assert.Null(derived.Description);
    }

    /// <summary>
    /// A URL that is not an absolute http or https address, credentials in the URL and a timeout out of range are each
    /// reported on their own field.
    /// </summary>
    [Fact]
    public void ApplyHttp_BadServer_IsReportedOnItsFields()
    {
        // Arrange
        var (editor, _) = Create();
        var relativeErrors = new List<(string Key, string Message)>();
        var credentialErrors = new List<(string Key, string Message)>();

        // Act
        editor.ApplyHttp(Http(), new HttpConnectionViewModel { BaseUrl = "ftp://example.com", TimeoutSeconds = 0 }, (key, message) => relativeErrors.Add((key, message)));
        editor.ApplyHttp(Http(), new HttpConnectionViewModel { BaseUrl = "https://user:secret@example.com", TimeoutSeconds = 3601 }, (key, message) => credentialErrors.Add((key, message)));

        // Assert
        Assert.Equal(
        [
            (nameof(HttpConnectionViewModel.BaseUrl), "The URL must be an absolute http:// or https:// address."),
            (nameof(HttpConnectionViewModel.TimeoutSeconds), "The timeout must be between 1 and 3600 seconds."),
        ], relativeErrors);
        Assert.Equal(
        [
            (nameof(HttpConnectionViewModel.BaseUrl), "Don't put credentials in the URL; use the authentication settings."),
            (nameof(HttpConnectionViewModel.TimeoutSeconds), "The timeout must be between 1 and 3600 seconds."),
        ], credentialErrors);
    }

    /// <summary>
    /// Each kind of authentication asks for what it needs, on that field.
    /// </summary>
    [Fact]
    public void ApplyHttp_Authentication_AsksForWhatEachKindNeeds()
    {
        // Arrange
        var (editor, _) = Create();
        var apiKey = new List<(string Key, string Message)>();
        var basic = new List<(string Key, string Message)>();
        var oauth = new List<(string Key, string Message)>();
        var openId = new List<(string Key, string Message)>();

        // Act
        editor.ApplyHttp(Http(), Valid(HttpAuthenticationType.ApiKey), (key, message) => apiKey.Add((key, message)));
        editor.ApplyHttp(Http(), Valid(HttpAuthenticationType.Basic), (key, message) => basic.Add((key, message)));
        editor.ApplyHttp(Http(), Valid(HttpAuthenticationType.OAuth2, tokenUrl: "http://login.example.com/token", grant: OAuthGrantType.Password), (key, message) => oauth.Add((key, message)));
        editor.ApplyHttp(Http(), Valid(HttpAuthenticationType.OpenIdConnect, authority: "not a url"), (key, message) => openId.Add((key, message)));

        // Assert
        Assert.Equal([(nameof(HttpConnectionViewModel.ApiKeyName), "The name of the API key's header or parameter is required.")], apiKey);
        Assert.Equal([(nameof(HttpConnectionViewModel.UserName), "The user name is required.")], basic);
        Assert.Equal(
        [
            (nameof(HttpConnectionViewModel.TokenUrl), "The token endpoint must be an absolute https:// URL."),
            (nameof(HttpConnectionViewModel.ClientId), "The client identifier is required."),
            (nameof(HttpConnectionViewModel.UserName), "The password grant needs a user name."),
        ], oauth);
        Assert.Equal(
        [
            (nameof(HttpConnectionViewModel.Authority), "The issuer must be an absolute https:// URL."),
            (nameof(HttpConnectionViewModel.ClientId), "The client identifier is required."),
        ], openId);
    }

    /// <summary>
    /// An Elasticsearch connection refuses OAuth 2.0 and OpenID Connect; an HTTP API connection accepts them.
    /// </summary>
    [Fact]
    public void ApplyHttp_Elasticsearch_RefusesTokenAuthentication()
    {
        // Arrange
        var (editor, _) = Create();
        var elasticsearch = new List<(string Key, string Message)>();
        var httpApi = new List<(string Key, string Message)>();
        var model = Valid(HttpAuthenticationType.OAuth2, tokenUrl: "https://login.example.com/token");
        model.ClientId = "client";

        // Act
        editor.ApplyHttp(new DataConnection { Connector = DataConnectorConstants.Connectors.Elasticsearch }, model, (key, message) => elasticsearch.Add((key, message)));
        editor.ApplyHttp(Http(), model, (key, message) => httpApi.Add((key, message)));

        // Assert
        Assert.Equal([(nameof(HttpConnectionViewModel.AuthenticationType), "Elasticsearch connections use no authentication, Basic, an API key or a bearer token.")], elasticsearch);
        Assert.Empty(httpApi);
    }

    /// <summary>
    /// The first header line without a name, or one that sets Host or Content-Length, is reported and stops the reading;
    /// the lines before it are kept.
    /// </summary>
    [Fact]
    public void ApplyHttp_BadHeader_IsReportedAndStopsTheReading()
    {
        // Arrange
        var (editor, _) = Create();
        var noName = Http();
        var host = Http();
        var noNameErrors = new List<(string Key, string Message)>();
        var hostErrors = new List<(string Key, string Message)>();
        var noNameModel = Valid(HttpAuthenticationType.None);
        noNameModel.Headers = "X-One: 1\n: nameless\nX-Two: 2";
        var hostModel = Valid(HttpAuthenticationType.None);
        hostModel.Headers = "X-One: 1\r\nhost: evil.example.com\r\nX-Two: 2";

        // Act
        editor.ApplyHttp(noName, noNameModel, (key, message) => noNameErrors.Add((key, message)));
        editor.ApplyHttp(host, hostModel, (key, message) => hostErrors.Add((key, message)));

        // Assert
        Assert.Equal([(nameof(HttpConnectionViewModel.Headers), "Write each header as Name: value, one per line.")], noNameErrors);
        Assert.Equal([(nameof(HttpConnectionViewModel.Headers), "The host header can't be set.")], hostErrors);
        Assert.Equal(["X-One"], noName.GetOrCreate<HttpConnectionSettings>().Headers.Select(header => header.Name));
        Assert.Equal(["X-One"], host.GetOrCreate<HttpConnectionSettings>().Headers.Select(header => header.Name));
    }

    /// <summary>
    /// Valid settings are stored trimmed, with every header; no secret is read from the form.
    /// </summary>
    [Fact]
    public void ApplyHttp_ValidSettings_AreStored()
    {
        // Arrange
        var (editor, _) = Create();
        var connection = Http();
        var errors = new List<(string Key, string Message)>();
        var model = new HttpConnectionViewModel
        {
            BaseUrl = " https://api.example.com/v1 ",
            TimeoutSeconds = 30,
            Headers = "Accept: application/json\nX-Tenant :  north ",
            AuthenticationType = HttpAuthenticationType.ApiKey,
            ApiKeyName = " X-Api-Key ",
            ApiKeyLocation = HttpApiKeyLocation.Header,
            ApiKeyPrefix = "Key ",
            ApiKey = new SecretInputViewModel { Value = "secret" },
            Scope = " read ",
        };

        // Act
        editor.ApplyHttp(connection, model, (key, message) => errors.Add((key, message)));

        // Assert
        Assert.Empty(errors);
        var settings = connection.GetOrCreate<HttpConnectionSettings>();
        Assert.Equal("https://api.example.com/v1", settings.BaseUrl);
        Assert.Equal(30, settings.TimeoutSeconds);
        Assert.Equal([("Accept", "application/json"), ("X-Tenant", "north")], settings.Headers.Select(header => (header.Name, header.Value)));
        Assert.Equal(HttpAuthenticationType.ApiKey, settings.Authentication.Type);
        Assert.Equal("X-Api-Key", settings.Authentication.ApiKeyName);
        Assert.Equal(HttpApiKeyLocation.Header, settings.Authentication.ApiKeyLocation);
        Assert.Equal("Key ", settings.Authentication.ApiKeyPrefix);
        Assert.Equal("read", settings.Authentication.Scope);
        Assert.DoesNotContain("secret", System.Text.Json.JsonSerializer.Serialize(settings));
    }

    /// <summary>
    /// A media folder with '.' or '..' segments is reported; slashes are normalized and an empty folder is stored as none.
    /// </summary>
    [Fact]
    public void ApplyMediaFiles_ChecksAndNormalizesTheFolder()
    {
        // Arrange
        var (editor, _) = Create();
        var climbing = new DataConnection();
        var nested = new DataConnection();
        var root = new DataConnection();
        var climbingErrors = new List<(string Key, string Message)>();
        var otherErrors = new List<(string Key, string Message)>();

        // Act
        editor.ApplyMediaFiles(climbing, new MediaFilesConnectionViewModel { Folder = "imports/../secrets" }, (key, message) => climbingErrors.Add((key, message)));
        editor.ApplyMediaFiles(nested, new MediaFilesConnectionViewModel { Folder = @" \imports\2026/ " }, (key, message) => otherErrors.Add((key, message)));
        editor.ApplyMediaFiles(root, new MediaFilesConnectionViewModel { Folder = " / " }, (key, message) => otherErrors.Add((key, message)));

        // Assert
        Assert.Equal([(nameof(MediaFilesConnectionViewModel.Folder), "The folder can't contain '.' or '..' segments.")], climbingErrors);
        Assert.Empty(otherErrors);
        Assert.Equal("imports/2026", nested.GetOrCreate<MediaFilesConnectionSettings>().Folder);
        Assert.Null(root.GetOrCreate<MediaFilesConnectionSettings>().Folder);
    }

    private static DataConnection Http()
        => new() { ItemId = "http1", Connector = DataConnectorConstants.Connectors.HttpApi };

    private static HttpConnectionViewModel Valid(HttpAuthenticationType type, string tokenUrl = null, string authority = null, OAuthGrantType grant = OAuthGrantType.ClientCredentials)
        => new()
        {
            BaseUrl = "https://api.example.com",
            TimeoutSeconds = 100,
            AuthenticationType = type,
            TokenUrl = tokenUrl,
            Authority = authority,
            GrantType = grant,
        };

    private static (DataConnectionEditor Editor, FakeDataConnectionStore Connections) Create()
    {
        var connections = new FakeDataConnectionStore();

        return (new DataConnectionEditor(connections, new PassThroughStringLocalizer<DataConnectionEditor>()), connections);
    }
}
