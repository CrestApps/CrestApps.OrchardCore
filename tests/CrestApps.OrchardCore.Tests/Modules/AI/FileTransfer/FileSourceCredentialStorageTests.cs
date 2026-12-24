using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Capabilities;
using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Ingestion;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.AI.FileSources.Recipes;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.FileTransfer;

/// <summary>
/// The credential of an FTP or SFTP file source given in clear text, by the API or a recipe, is stored protected so the
/// client that connects can read it, and stays with the server it was entered for. Runs the services the FTP and SFTP
/// features register, with the real catalog manager and handlers, and reads the credential as the client factories do.
/// </summary>
public sealed class FileSourceCredentialStorageTests : IAsyncLifetime
{
    private const string SourceId = "4fs00000000000000000000001";

    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly RecordingLogger<FileSourcesStep> _logger = new();
    private readonly List<FileSource> _stored = [];

    private ServiceProvider _services;
    private AsyncServiceScope _scope;
    private SourceCatalogManager<FileSource> _manager;

    public ValueTask InitializeAsync()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSingleton<IDataProtectionProvider>(_protection);
        services.AddSingleton(TimeProvider.System);

        // The File Sources feature adds this one, ahead of every handler that reads the data.
        services.AddImportedSecretProtection<FileSource>();
        new CrestApps.OrchardCore.AI.FileSources.Ftp.Startup().ConfigureServices(services);
        new CrestApps.OrchardCore.AI.FileSources.Sftp.Startup().ConfigureServices(services);

        var dataSources = new Mock<IAIDataSourceStore>();
        dataSources
            .Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIDataSource { ItemId = "data-source-1", Source = AIDataSourceSourceTypes.File });

        services.AddSingleton(dataSources.Object);
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
        services.AddSingleton(Mock.Of<IAIDataSourceIndexingQueue>());
        services.AddSingleton(Mock.Of<IIngestionItemStateStore>());
        services.AddSingleton(Mock.Of<IAIDeploymentManager>());
        services.AddSingleton(Mock.Of<IAIDeploymentCapabilityService>());

        var catalog = new Mock<ISourceCatalog<FileSource>>();
        catalog
            .Setup(c => c.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_stored.Find(source => source.ItemId == id)));
        catalog
            .Setup(c => c.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string source, CancellationToken _) => ValueTask.FromResult<IReadOnlyCollection<FileSource>>(_stored.FindAll(item => item.Source == source)));
        catalog
            .Setup(c => c.CreateAsync(It.IsAny<FileSource>(), It.IsAny<CancellationToken>()))
            .Callback((FileSource source, CancellationToken _) => _stored.Add(source))
            .Returns(ValueTask.CompletedTask);

        _services = services.BuildServiceProvider();
        _scope = _services.CreateAsyncScope();
        _manager = new SourceCatalogManager<FileSource>(
            catalog.Object,
            _scope.ServiceProvider.GetServices<ICatalogEntryHandler<FileSource>>(),
            NullLogger<SourceCatalogManager<FileSource>>.Instance);

        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    [Fact]
    public async Task Post_StoresClearTextCredentials_AsTheClientReadsThem()
    {
        // Act
        var result = await PostAsync("""
            { "Source": "Sftp", "DisplayText": "Policies", "AIDataSourceId": "data-source-1", "Properties": { "SftpConnectionMetadata":
              { "Host": "files.example.com", "Username": "reader", "Password": "p1", "PrivateKey": "k1", "Passphrase": "f1", "ProxyHost": "proxy.example.com", "ProxyPassword": "x1" } } }
            """);

        // Assert
        Assert.IsType<Created<FileSource>>(result);

        var connection = Assert.Single(_stored).GetOrCreate<SftpConnectionMetadata>();

        Assert.Equal("p1", await ReadSftpAsync(connection.Password));
        Assert.Equal("k1", await ReadSftpAsync(connection.PrivateKey));
        Assert.Equal("f1", await ReadSftpAsync(connection.Passphrase));
        Assert.Equal("x1", await ReadSftpAsync(connection.ProxyPassword));
    }

    [Fact]
    public async Task Put_ThatMovesTheServer_WithANewCredential_StoresItAsTheClientReadsIt()
    {
        // Arrange
        AddSftp();

        // Act
        var result = await PutAsync("""{ "Properties": { "SftpConnectionMetadata": { "Host": "new.example.net", "Password": "new-password" } } }""");

        // Assert
        Assert.IsType<Ok<FileSource>>(result);

        var connection = _stored[0].GetOrCreate<SftpConnectionMetadata>();

        Assert.Equal("new.example.net", connection.Host);
        Assert.Equal("new-password", await ReadSftpAsync(connection.Password));
    }

    [Fact]
    public async Task Put_ThatMovesTheServer_WithoutTheCredential_IsRefused()
    {
        // Arrange
        AddSftp();

        // Act
        var result = await PutAsync("""{ "Properties": { "SftpConnectionMetadata": { "Host": "new.example.net" } } }""");

        // Assert
        Assert.IsType<ValidationProblem>(result);
        Assert.Equal("files.example.com", _stored[0].GetOrCreate<SftpConnectionMetadata>().Host);
    }

    [Fact]
    public async Task AnEncryptedCredential_IsRefusedByTheApi_AndNothingIsSaved()
    {
        // Arrange: whoever has an encrypted password may not know it, and could have it sent to a server of their own.
        var encrypted = _protection.ProtectSetting(SftpResourceConstants.DataProtectionPurpose, "someones-password");
        var properties = $$"""{ "SftpConnectionMetadata": { "Host": "new.example.net", "Username": "reader", "Password": "{{encrypted}}" } }""";

        // Act
        var posted = await PostAsync($$"""{ "Source": "Sftp", "DisplayText": "Other", "AIDataSourceId": "data-source-1", "Properties": {{properties}} }""");
        var countAfterPost = _stored.Count;
        AddSftp();
        var put = await PutAsync($$"""{ "Properties": {{properties}} }""");

        // Assert
        foreach (var result in new[] { posted, put })
        {
            var error = Assert.Single(Assert.IsType<ValidationProblem>(result).ProblemDetails.Errors);
            Assert.Equal("Properties.SftpConnectionMetadata.Password", error.Key);
            Assert.Equal(IngestionSourceCredentials.ProtectedMessage, Assert.Single(error.Value));
        }

        Assert.Equal(0, countAfterPost);
        Assert.Equal("files.example.com", _stored[0].GetOrCreate<SftpConnectionMetadata>().Host);
    }

    [Fact]
    public async Task AnEncryptedCredential_IsLeftOutOfARecipe()
    {
        // Arrange
        var encrypted = _protection.ProtectSetting(FtpResourceConstants.DataProtectionPurpose, "someones-password");

        // Act
        await ImportAsync($$"""{ "Host": "files.example.com", "Username": "reader", "Password": "{{encrypted}}" }""");

        // Assert
        Assert.All(_stored, source => Assert.True(string.IsNullOrEmpty(source.GetOrCreate<FtpConnectionMetadata>().Password)));
        Assert.Contains("FtpConnectionMetadata.Password", _logger.At(LogLevel.Warning).First(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Put_OnTheSameServer_DoesNotProtectTheStoredCredentialAgain()
    {
        // Arrange
        AddSftp();
        var stored = _stored[0].GetOrCreate<SftpConnectionMetadata>().Password;

        // Act
        var result = await PutAsync("""{ "Properties": { "SftpConnectionMetadata": { "Username": "other" } } }""");

        // Assert
        Assert.IsType<Ok<FileSource>>(result);

        var connection = _stored[0].GetOrCreate<SftpConnectionMetadata>();

        Assert.Equal("other", connection.Username);
        Assert.Equal(stored, connection.Password);
        Assert.Equal("stored-password", await ReadSftpAsync(connection.Password));
    }

    [Theory]
    [InlineData("""{ "Host": "new.example.net" }""")]
    [InlineData("""{ "Host": "new.example.net", "Password": "" }""")]
    [InlineData("""{ "Host": "new.example.net", "Password": null }""")]
    [InlineData("""{ "Port": 2121 }""")]
    public async Task ARecipeThatMovesTheServer_WithoutTheCredential_RemovesTheStoredOne_AndLogsIt(string connection)
    {
        // Arrange
        AddFtp();

        // Act
        var errors = await ImportAsync(connection);

        // Assert
        Assert.Empty(errors);
        Assert.Null(_stored[0].GetOrCreate<FtpConnectionMetadata>().Password);

        var warning = Assert.Single(_logger.Entries, entry => entry.Level == LogLevel.Warning).Message;

        Assert.Contains("Policies", warning, StringComparison.Ordinal);
        Assert.Contains("FtpConnectionMetadata.Password", warning, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{ "Username": "other" }""")]
    [InlineData("""{ "Host": "files.example.com", "Port": 21, "Password": "" }""")]
    [InlineData("""{ "Host": "files.example.com", "Password": "  " }""")]
    public async Task ARecipeOnTheSameServer_WithoutTheCredential_KeepsTheStoredOne(string connection)
    {
        // Arrange
        AddFtp();
        var stored = _stored[0].GetOrCreate<FtpConnectionMetadata>().Password;

        // Act
        var errors = await ImportAsync(connection);

        // Assert
        Assert.Empty(errors);
        Assert.Equal(stored, _stored[0].GetOrCreate<FtpConnectionMetadata>().Password);
        Assert.DoesNotContain(_logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Theory]
    [InlineData("""{ "Host": "new.example.net", "Password": "new-password" }""")]
    [InlineData("""{ "host": "new.example.net", "password": "new-password" }""")]
    public async Task ARecipeThatMovesTheServer_WithItsCredential_StoresItAsTheClientReadsIt(string connection)
    {
        // Arrange
        AddFtp();

        // Act
        var errors = await ImportAsync(connection);

        // Assert
        Assert.Empty(errors);

        var saved = _stored[0].GetOrCreate<FtpConnectionMetadata>();

        Assert.Equal("new.example.net", saved.Host);
        Assert.Equal("new-password", await ReadAsync(FtpResourceConstants.DataProtectionPurpose, saved.Password));
        Assert.DoesNotContain(_logger.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task ARecipeThatAddsASource_StoresItsClearTextCredentialAsTheClientReadsIt()
    {
        // Act
        var errors = await ImportAsync("""{ "Host": "files.example.com", "Username": "reader", "Password": "recipe-password" }""");

        // Assert
        Assert.Empty(errors);
        Assert.Equal("recipe-password", await ReadAsync(FtpResourceConstants.DataProtectionPurpose, Assert.Single(_stored).GetOrCreate<FtpConnectionMetadata>().Password));
    }

    private void AddFtp()
    {
        var source = new FileSource { ItemId = SourceId, Source = FtpIngestionConnector.ConnectorName, DisplayText = "Policies", AIDataSourceId = "data-source-1" };

        source.Put(new FtpConnectionMetadata
        {
            Host = "files.example.com",
            Username = "reader",
            Password = _protection.ProtectSetting(FtpResourceConstants.DataProtectionPurpose, "stored-password"),
        });

        _stored.Add(source);
    }

    private void AddSftp()
    {
        var source = new FileSource { ItemId = SourceId, Source = SftpIngestionConnector.ConnectorName, DisplayText = "Policies", AIDataSourceId = "data-source-1" };

        source.Put(new SftpConnectionMetadata
        {
            Host = "files.example.com",
            Username = "reader",
            Password = _protection.ProtectSetting(SftpResourceConstants.DataProtectionPurpose, "stored-password"),
        });

        _stored.Add(source);
    }

    private Task<IList<string>> ImportAsync(string connection)
    {
        var step = new FileSourcesStep(
            _manager,
            _services.GetRequiredService<IOptions<IngestionConnectorOptions>>(),
            _logger,
            RecipeRoundTrip.Localizer<FileSourcesStep>());

        return RecipeRoundTrip.RunAsync(step, JsonNode.Parse($$"""
            { "name": "FileSources", "Sources": [ { "ItemId": "{{SourceId}}", "Source": "Ftp", "DisplayText": "Policies", "AIDataSourceId": "data-source-1",
              "Properties": { "FtpConnectionMetadata": {{connection}} } } ] }
            """).AsObject());
    }

    private async Task<IResult> PostAsync(string body)
        => (await AISourceCatalogApi.CreateAsync(JsonNode.Parse(body).AsObject(), "file-sources", "file source", AIPermissions.ManageAIDataSources, CreateContext(), Authorization(), _manager)).Result;

    private async Task<IResult> PutAsync(string body)
        => (await AISourceCatalogApi.UpdateAsync(SourceId, JsonNode.Parse(body).AsObject(), AIPermissions.ManageAIDataSources, CreateContext(), Authorization(), _manager)).Result;

    private ValueTask<string> ReadSftpAsync(string storedValue)
        => ReadAsync(SftpResourceConstants.DataProtectionPurpose, storedValue);

    private ValueTask<string> ReadAsync(string purpose, string storedValue)
        => _scope.ServiceProvider.GetRequiredService<ICredentialReader>().ReadAsync(
            new CredentialContext(_stored[0], "credential", storedValue, purpose),
            TestContext.Current.CancellationToken);

    private static DefaultHttpContext CreateContext()
        => new()
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "manager")], "Identity.Application")),
        };

    private static FakeAuthorizationService Authorization()
        => new((permission, _) => permission.Name == AIPermissions.ManageAIDataSources.Name);
}
