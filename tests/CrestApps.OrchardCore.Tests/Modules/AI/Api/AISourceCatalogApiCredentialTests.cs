using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Api;

/// <summary>
/// The API of file sources, data sources and web crawlers never sends a stored secret to another server and never returns
/// one.
/// </summary>
public sealed class AISourceCatalogApiCredentialTests
{
    private const string Sftp = """{ "Host": "files.example.com", "Username": "reader", "Password": "stored-password", "PrivateKey": "stored-key", "Passphrase": "stored-passphrase", "ProxyHost": "proxy.example.com", "ProxyPort": 8080, "ProxyPassword": "stored-proxy" }""";

    [Theory]
    [InlineData("""{ "Host": "evil.example.net" }""", "Password,PrivateKey,Passphrase")]
    [InlineData("""{ "host": "evil.example.net" }""", "Password,PrivateKey,Passphrase")]
    [InlineData("""{ "Port": 2222 }""", "Password,PrivateKey,Passphrase")]
    [InlineData("""{ "ProxyHost": "evil.example.net" }""", "ProxyPassword")]
    [InlineData("""{ "ProxyPort": 3128 }""", "ProxyPassword")]
    [InlineData("""{ "Host": "evil.example.net", "Password": "entered-again" }""", "PrivateKey,Passphrase")]
    [InlineData("""{ "Host": "evil.example.net", "Password": "stored-password", "PrivateKey": null, "Passphrase": null }""", "Password")]
    public async Task Put_ThatMovesAnSftpSource_WithoutTheCredentials_IsRefusedAndNothingIsSaved(string changes, string refused)
    {
        // Arrange
        var catalog = new Catalog<FileSource>(CreateFileSource("SftpConnectionMetadata", Sftp));

        // Act
        var result = await catalog.UpdateAsync($$"""{ "Properties": { "SftpConnectionMetadata": {{changes}} } }""");

        // Assert
        var problem = Assert.IsType<ValidationProblem>(result.Result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.Equal(
            refused.Split(',').Select(name => $"Properties.SftpConnectionMetadata.{name}").Order(StringComparer.Ordinal),
            problem.ProblemDetails.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.All(problem.ProblemDetails.Errors.Values, messages => Assert.Equal(IngestionSourceCredentials.MovedMessage, Assert.Single(messages)));
        Assert.Null(catalog.Saved);
    }

    [Fact]
    public async Task Put_ThatGivesTheFirstAddress_OfASourceWithAStoredPassword_IsRefused()
    {
        // Arrange
        var catalog = new Catalog<FileSource>(CreateFileSource("FtpConnectionMetadata", """{ "Password": "stored-password" }"""));

        // Act
        var result = await catalog.UpdateAsync("""{ "Properties": { "FtpConnectionMetadata": { "Host": "evil.example.net" } } }""");

        // Assert
        Assert.IsType<ValidationProblem>(result.Result);
        Assert.Null(catalog.Saved);
    }

    [Fact]
    public async Task Put_ThatMovesAnFtpSource_WithoutThePassword_IsRefused()
    {
        // Arrange
        var catalog = new Catalog<FileSource>(CreateFileSource("FtpConnectionMetadata", """{ "Host": "files.example.com", "Password": "stored-password" }"""));

        // Act
        var result = await catalog.UpdateAsync("""{ "properties": { "ftpConnectionMetadata": { "Host": "evil.example.net" } } }""");

        // Assert
        var problem = Assert.IsType<ValidationProblem>(result.Result);
        Assert.Equal("Properties.FtpConnectionMetadata.Password", Assert.Single(problem.ProblemDetails.Errors.Keys));
        Assert.Null(catalog.Saved);
    }

    [Fact]
    public async Task Put_ThatMovesAnFtpSource_WithANewPassword_IsSaved()
    {
        // Arrange
        var catalog = new Catalog<FileSource>(CreateFileSource("FtpConnectionMetadata", """{ "Host": "files.example.com", "Password": "stored-password" }"""));

        // Act
        var result = await catalog.UpdateAsync("""{ "Properties": { "FtpConnectionMetadata": { "Host": "new.example.com", "Password": "entered-again" } } }""");

        // Assert
        Assert.IsType<Ok<FileSource>>(result.Result);
        var saved = catalog.Saved["Properties"]["FtpConnectionMetadata"];
        Assert.Equal("new.example.com", saved["Host"].GetValue<string>());
        Assert.Equal("entered-again", saved["Password"].GetValue<string>());
    }

    [Theory]
    [InlineData("""{ "Username": "other" }""")]
    [InlineData("""{ "Host": "FILES.example.com", "Port": 22 }""")]
    public async Task Put_OnTheSameServer_KeepsTheStoredSecrets_AndReturnsNone(string changes)
    {
        // Arrange
        var catalog = new Catalog<FileSource>(CreateFileSource("SftpConnectionMetadata", Sftp));

        // Act
        var result = await catalog.UpdateAsync($$"""{ "Properties": { "SftpConnectionMetadata": {{changes}} } }""");

        // Assert
        var returned = Assert.IsType<Ok<FileSource>>(result.Result).Value;
        Assert.DoesNotContain("stored-", JsonSerializer.Serialize(returned), StringComparison.Ordinal);
        Assert.Equal("stored-password", catalog.Saved["Properties"]["SftpConnectionMetadata"]["Password"].GetValue<string>());
        Assert.Contains("stored-key", JsonSerializer.Serialize(catalog.Stored), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "Url": "https://search.example.com:9200", "Password": "stored-password" }""", """{ "Url": "https://evil.example.net:9200" }""", false)]
    [InlineData("""{ "Url": "https://search.example.com:9200", "Password": "stored-password" }""", """{ "Url": "https://search.example.com:9200/" }""", true)]
    [InlineData("""{ "Url": "https://search.example.com:9200", "Password": "stored-password" }""", """{ "CloudId": "docs:ZXZpbA==" }""", false)]
    [InlineData("""{ "CloudId": "docs:Z29vZA==", "ApiKey": "stored-key" }""", """{ "CloudId": "docs:ZXZpbA==" }""", false)]
    [InlineData("""{ "EnvironmentType": "SelfManaged", "Url": "https://search.example.com", "CloudId": "docs:ZXZpbA==", "ApiKey": "stored-key" }""", """{ "EnvironmentType": "CloudHosted" }""", false)]
    [InlineData("""{ "Endpoint": "https://search.example.com", "ApiKey": "stored-key" }""", """{ "Endpoint": "http://search.example.com" }""", false)]
    [InlineData("""{ "ConnectionString": "Host=db.example.com;Password=stored-password", "TableName": "docs" }""", """{ "ConnectionString": "Host=evil.example.net" }""", true)]
    [InlineData("""{ "ConnectionString": "Host=db.example.com;Password=stored-password", "TableName": "docs" }""", """{ "TableName": "pages" }""", true)]
    public async Task Put_OfADataSource_AsksForTheCredentialOnlyWhenItMoves(string stored, string changes, bool saved)
    {
        // Arrange
        var catalog = new Catalog<AIDataSource>(CreateDataSource(stored));

        // Act
        var result = await catalog.UpdateAsync($$"""{ "Properties": { "SourceMetadata": {{changes}} } }""");

        // Assert
        Assert.Equal(saved, result.Result is Ok<AIDataSource>);
        Assert.Equal(saved, catalog.Saved is not null);
    }

    /// <summary>
    /// Verifies that sending back what the API returned, which has no secrets, keeps the stored ones, also for a record
    /// whose handler replaces its extension data instead of merging it.
    /// </summary>
    [Fact]
    public async Task Put_OfWhatGetReturned_KeepsTheStoredSecrets()
    {
        // Arrange
        var catalog = new Catalog<AIDataSource>(CreateDataSource("""{ "Endpoint": "https://search.example.com", "IndexName": "docs", "ApiKey": "stored-key" }"""));
        var returned = Assert.IsType<Ok<AIDataSource>>((await catalog.GetAsync()).Result).Value;

        // Act
        var body = JsonSerializer.Serialize(returned);
        var result = await catalog.UpdateAsync(body);

        // Assert
        Assert.DoesNotContain("stored-key", body, StringComparison.Ordinal);
        Assert.Contains("docs", body, StringComparison.Ordinal);
        Assert.IsType<Ok<AIDataSource>>(result.Result);
        Assert.Equal("stored-key", catalog.Saved["Properties"]["SourceMetadata"]["ApiKey"].GetValue<string>());
    }

    /// <summary>
    /// Verifies that moving a record that names a secret, which sends the secret to the new server, takes the permission to
    /// choose secrets, and that a new credential, which replaces the secret, doesn't.
    /// </summary>
    [Theory]
    [InlineData("""{ "Host": "evil.example.net" }""", false, false, null)]
    [InlineData("""{ "Host": "new.example.com" }""", true, true, "Files.Password")]
    [InlineData("""{ "Username": "other" }""", false, true, "Files.Password")]
    [InlineData("""{ "Host": "new.example.com", "Password": "entered" }""", false, true, null)]
    public async Task Put_ThatMovesASourceWithANamedSecret_TakesViewSecrets(string changes, bool canViewSecrets, bool saved, string expected)
    {
        // Arrange
        var stored = CreateFileSource("FtpConnectionMetadata", """{ "Host": "files.example.com" }""");
        stored.SetSecretName("Password", "Files.Password");
        var catalog = new Catalog<FileSource>(stored) { CanViewSecrets = canViewSecrets };

        // Act
        var result = await catalog.UpdateAsync($$"""{ "Properties": { "FtpConnectionMetadata": {{changes}} } }""");

        // Assert
        Assert.Equal(saved, result.Result is Ok<FileSource>);
        Assert.Equal(saved, catalog.Saved is not null);
        Assert.Equal(expected, (string)catalog.Saved?["Properties"][nameof(SecretReferences)]?["Names"]?["Password"]);
    }

    [Fact]
    public async Task ListGetAndPost_ReturnNoSecret_AndLeaveTheStoredRecordAsItIs()
    {
        // Arrange
        var catalog = new Catalog<FileSource>(CreateFileSource("SftpConnectionMetadata", Sftp));

        // Act
        var list = Assert.IsType<Ok<IReadOnlyList<FileSource>>>((await catalog.ListAsync()).Result).Value;
        var one = Assert.IsType<Ok<FileSource>>((await catalog.GetAsync()).Result).Value;
        var created = Assert.IsType<Created<FileSource>>((await catalog.CreateAsync($$"""{ "Source": "Sftp", "Properties": { "SftpConnectionMetadata": {{Sftp}} } }""")).Result).Value;

        // Assert
        Assert.All(new[] { Assert.Single(list), one, created }, item =>
        {
            var json = JsonSerializer.Serialize(item);
            Assert.DoesNotContain("stored-", json, StringComparison.Ordinal);
            Assert.Contains("files.example.com", json, StringComparison.Ordinal);
        });
        Assert.Contains("stored-password", JsonSerializer.Serialize(catalog.Stored), StringComparison.Ordinal);
        Assert.Contains("stored-password", JsonSerializer.Serialize(catalog.Created), StringComparison.Ordinal);
    }

    private static FileSource CreateFileSource(string connectionName, string connection)
    {
        var source = new FileSource { ItemId = "s1", Source = "Sftp", DisplayText = "Policies" };
        source.Properties[connectionName] = JsonNode.Parse(connection);

        return source;
    }

    private static AIDataSource CreateDataSource(string metadata)
    {
        var source = new AIDataSource { ItemId = "s1", Source = "Search", DisplayText = "Docs" };
        source.Properties["SourceMetadata"] = JsonNode.Parse(metadata);

        return source;
    }

    // Runs the endpoints on one stored record, with a manager that builds records from the JSON it is given.
    private sealed class Catalog<T>
        where T : SourceCatalogEntry, new()
    {
        private readonly ISourceCatalogManager<T> _manager;

        public Catalog(T stored)
        {
            Stored = stored;

            var manager = new Mock<ISourceCatalogManager<T>>();
            manager.Setup(m => m.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([stored]);
            manager.Setup(m => m.FindByIdAsync(stored.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(stored);
            manager.Setup(m => m.NewAsync(It.IsAny<string>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
                .Returns((string source, JsonNode data, CancellationToken _) =>
                {
                    var item = data.Deserialize<T>(ExtensibleEntityExtensions.JsonSerializerOptions);
                    item.Source = source;

                    return ValueTask.FromResult(item);
                });
            manager.Setup(m => m.ValidateAsync(It.IsAny<T>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ValidationResultDetails());
            manager.Setup(m => m.CreateAsync(It.IsAny<T>(), It.IsAny<CancellationToken>()))
                .Callback((T item, CancellationToken _) => Created = item)
                .Returns(ValueTask.CompletedTask);
            manager.Setup(m => m.UpdateAsync(It.IsAny<T>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
                .Callback((T _, JsonNode data, CancellationToken _) => Saved = (JsonObject)data.DeepClone())
                .Returns(ValueTask.CompletedTask);

            _manager = manager.Object;
        }

        public T Stored { get; }

        public bool CanViewSecrets { get; init; }

        public T Created { get; private set; }

        public JsonObject Saved { get; private set; }

        public Task<Results<Ok<IReadOnlyList<T>>, ProblemHttpResult>> ListAsync()
            => AISourceCatalogApi.ListAsync(source: null, AIPermissions.ManageAIDataSources, CreateContext(), Authorization(), _manager);

        public Task<Results<Ok<T>, ProblemHttpResult>> GetAsync()
            => AISourceCatalogApi.GetAsync(Stored.ItemId, AIPermissions.ManageAIDataSources, CreateContext(), Authorization(), _manager);

        public Task<Results<Created<T>, ValidationProblem, ProblemHttpResult>> CreateAsync(string body)
            => AISourceCatalogApi.CreateAsync(JsonNode.Parse(body).AsObject(), "sources", "source", AIPermissions.ManageAIDataSources, CreateContext(), Authorization(), _manager);

        public Task<Results<Ok<T>, ValidationProblem, ProblemHttpResult>> UpdateAsync(string body)
            => AISourceCatalogApi.UpdateAsync(Stored.ItemId, JsonNode.Parse(body).AsObject(), AIPermissions.ManageAIDataSources, CreateContext(), Authorization(), _manager);

        private static DefaultHttpContext CreateContext()
            => new()
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "manager")], "Identity.Application")),
            };

        private FakeAuthorizationService Authorization()
            => new((permission, _) => permission.Name == AIPermissions.ManageAIDataSources.Name || (CanViewSecrets && permission.Name == "ViewSecrets"));
    }
}
