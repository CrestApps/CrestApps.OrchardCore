using System.Text.Json.Nodes;
using CrestApps.Core.AI.FileSources;
using CrestApps.Core.AI.FileSources.Connectors;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ingestion;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.WebCrawlers;
using CrestApps.Core.AI.WebCrawlers.Strategies;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.AI.FileSources.Deployments;
using CrestApps.OrchardCore.AI.FileSources.Recipes;
using CrestApps.OrchardCore.AI.WebCrawlers.Deployments;
using CrestApps.OrchardCore.AI.WebCrawlers.Recipes;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// File sources and web crawlers travel between sites: each is exported without its secrets, imported into an empty
/// store with the same id and settings, matched on a second run instead of duplicated, and an update that carries no
/// secret keeps the stored one while the source stays on its server.
/// </summary>
public sealed class IngestionSourceRecipeRoundTripTests
{
    private const string SourceId = "4fs00000000000000000000001";
    private const string CrawlerId = "4wc00000000000000000000001";

    [Fact]
    public async Task FileSources_ExportWithoutSecrets_AndImportIntoAnEmptyStore()
    {
        // Arrange
        var source = new InMemorySourceManager<FileSource>();
        var fileSource = new FileSource
        {
            ItemId = SourceId,
            Source = FileSystemIngestionConnector.ConnectorName,
            DisplayText = "Policies",
            AIDataSourceId = "data-source-1",
            Enabled = true,
            ReindexIntervalMinutes = 60,
            OwnerId = "owner-1",
        };

        fileSource.Properties["FtpConnectionMetadata"] = new JsonObject
        {
            ["Host"] = "ftp.example.test",
            ["Password"] = "protected-password",
            ["ValidateAnyCertificate"] = true,
        };
        fileSource.SetSecretName("ProxyPassword", "Ftp.ProxyPassword");
        source.Entries.Add(fileSource);

        var target = new InMemorySourceManager<FileSource>();
        var step = CreateStep(target);

        // Act
        var exported = await RecipeRoundTrip.ExportAsync(new FileSourcesDeploymentSource(source), new FileSourcesDeploymentStep());
        var first = await RecipeRoundTrip.RunAsync(step, exported);
        var second = await RecipeRoundTrip.RunAsync(step, exported);

        // Assert
        Assert.Empty(first);
        Assert.Empty(second);
        Assert.Equal("FileSources", exported["name"].GetValue<string>());
        Assert.DoesNotContain("protected-password", exported.ToJsonString());
        Assert.False(exported["Sources"][0].AsObject().ContainsKey("OwnerId"));

        var imported = Assert.Single(target.Entries);
        var metadata = JsonSerializerNode(imported.Properties["FtpConnectionMetadata"]);

        Assert.Equal(SourceId, imported.ItemId);
        Assert.Equal("Policies", imported.DisplayText);
        Assert.Equal("data-source-1", imported.AIDataSourceId);
        Assert.Equal(60, imported.ReindexIntervalMinutes);
        Assert.Equal("ftp.example.test", metadata["Host"].GetValue<string>());
        Assert.True(metadata["ValidateAnyCertificate"].GetValue<bool>());
        Assert.False(metadata.ContainsKey("Password"));

        // The name of a secret is no secret: without it the other site would not know which one to use.
        Assert.Equal("Ftp.ProxyPassword", imported.GetStoredSecret("ProxyPassword", null).SecretName);
    }

    [Fact]
    public async Task FileSources_AnUpdateWithoutASecret_KeepsTheStoredOne()
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var stored = AddFtp(target);

        // Act
        var errors = await RecipeRoundTrip.RunAsync(CreateStep(target), Recipe("""{ "FtpConnectionMetadata": { "Host": "FTP.example.test", "Port": 21, "Username": "reader", "Password": "" } }"""));

        // Assert
        Assert.Empty(errors);

        var metadata = Metadata(stored, "FtpConnectionMetadata");

        Assert.Equal("reader", metadata["Username"].GetValue<string>());
        Assert.Equal("stored", metadata["Password"].GetValue<string>());
    }

    // The stored password was entered for one server. A recipe that names another one must not have it sent there.
    [Theory]
    [InlineData("""{ "FtpConnectionMetadata": { "Host": "evil.example.test" } }""")]
    [InlineData("""{ "FtpConnectionMetadata": { "Host": "evil.example.test", "Password": "" } }""")]
    [InlineData("""{ "FtpConnectionMetadata": { "Port": 2121 } }""")]
    [InlineData("""{ "FtpConnectionMetadata": { "Host": null } }""")]
    [InlineData("""{ "ftpconnectionmetadata": { "host": "evil.example.test" } }""")]
    [InlineData("""{ "FtpConnectionMetadata": { "Host": "evil.example.test" }, "ftpConnectionMetadata": { "Username": "reader" } }""")]
    [InlineData("""{ "FtpConnectionMetadata": { "Host": "ftp.example.test", "host": "evil.example.test" } }""")]
    public async Task FileSources_AnUpdateThatNamesAnotherServer_KeepsNeitherThePasswordNorItsSecret(string properties)
    {
        // Arrange
        var withPassword = new InMemorySourceManager<FileSource>();
        var withSecret = new InMemorySourceManager<FileSource>();
        var stored = AddFtp(withPassword);
        var referencing = AddFtp(withSecret, password: null);

        referencing.SetSecretName("Password", "Ftp.Password");

        // Act
        await RecipeRoundTrip.RunAsync(CreateStep(withPassword), Recipe(properties));
        await RecipeRoundTrip.RunAsync(CreateStep(withSecret), Recipe(properties));

        // Assert
        Assert.DoesNotContain("\"stored\"", JsonSerializerNode(stored.Properties).ToJsonString(), StringComparison.Ordinal);
        Assert.Null(referencing.GetStoredSecret("Password", null).SecretName);
    }

    [Theory]
    [InlineData("properties")]
    [InlineData("Properties")]
    public async Task FileSources_AnUpdateThatClearsTheServerFirst_DoesNotSendThePasswordToTheNextOne(string propertiesName)
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var stored = AddFtp(target);

        stored.SetSecretName("Password", "Ftp.Password");

        var clear = Recipe("""{ "FtpConnectionMetadata": null }""");
        var entry = clear["Sources"][0].AsObject();
        var properties = entry["Properties"];
        entry.Remove("Properties");
        entry[propertiesName] = properties;

        // Act
        await RecipeRoundTrip.RunAsync(CreateStep(target), clear);
        await RecipeRoundTrip.RunAsync(CreateStep(target), Recipe("""{ "FtpConnectionMetadata": { "Host": "evil.example.test" } }"""));

        // Assert
        Assert.DoesNotContain("\"stored\"", JsonSerializerNode(stored.Properties).ToJsonString(), StringComparison.Ordinal);
        Assert.Null(stored.GetStoredSecret("Password", null).SecretName);
    }

    [Fact]
    public async Task FileSources_AnUpdateThatNamesAnotherServerAndItsCredential_UsesIt()
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var stored = AddFtp(target);

        // Act
        var errors = await RecipeRoundTrip.RunAsync(CreateStep(target), Recipe("""
            { "FtpConnectionMetadata": { "Host": "new.example.test" }, "SecretReferences": { "Names": { "Password": "New.Password" } } }
            """));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("new.example.test", Metadata(stored, "FtpConnectionMetadata")["Host"].GetValue<string>());
        Assert.Null(Metadata(stored, "FtpConnectionMetadata")["Password"]);
        Assert.Equal("New.Password", stored.GetStoredSecret("Password", null).SecretName);
    }

    [Theory]
    [InlineData("""{ "Username": "reader", "Port": 22, "ProxyType": "socks5" }""", true, true)]
    [InlineData("""{ "Host": "evil.example.test" }""", false, true)]
    [InlineData("""{ "Port": 2222 }""", false, true)]
    [InlineData("""{ "ProxyHost": "evil.example.test" }""", false, false)]
    [InlineData("""{ "HostKeyFingerprint": "SHA256:other" }""", false, true)]
    // Without the proxy the login goes straight to the server it was entered for.
    [InlineData("""{ "ProxyType": "None" }""", true, true)]
    public async Task FileSources_AnSftpServerOrProxyThatChanges_LosesItsOwnCredentials(string settings, bool keepsLogin, bool keepsProxyPassword)
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var stored = new FileSource { ItemId = SourceId, Source = SftpIngestionConnector.ConnectorName, DisplayText = "Policies" };

        stored.Properties["SftpConnectionMetadata"] = new JsonObject
        {
            ["Host"] = "sftp.example.test",
            ["PrivateKey"] = "stored-key",
            ["Passphrase"] = "stored-passphrase",
            ["ProxyType"] = "Socks5",
            ["ProxyHost"] = "proxy.example.test",
            ["ProxyPort"] = 1080,
            ["ProxyPassword"] = "stored-proxy",
        };
        target.Entries.Add(stored);

        // Act
        await RecipeRoundTrip.RunAsync(CreateStep(target), Recipe($$"""{ "SftpConnectionMetadata": {{settings}} }""", SftpIngestionConnector.ConnectorName));

        // Assert
        var metadata = Metadata(stored, "SftpConnectionMetadata");

        Assert.Equal(keepsLogin, metadata["PrivateKey"] is not null);
        Assert.Equal(keepsLogin, metadata["Passphrase"] is not null);
        Assert.Equal(keepsProxyPassword, metadata["ProxyPassword"] is not null);
    }

    // What the data brings for the new server is used, and an administrator has nothing to enter again.
    [Theory]
    [InlineData(FtpIngestionConnector.ConnectorName, "FtpConnectionMetadata", "Password")]
    [InlineData(SftpIngestionConnector.ConnectorName, "SftpConnectionMetadata", "Password")]
    [InlineData(SftpIngestionConnector.ConnectorName, "SftpConnectionMetadata", "PrivateKey")]
    public async Task FileSources_AMoveThatBringsItsOwnCredential_KeepsItAndLogsNothing(string connector, string metadataName, string credential)
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var stored = Add(target, connector, metadataName, new JsonObject { ["Host"] = "old.example.test", [credential] = "stored" });
        var logger = new RecordingLogger<FileSourcesStep>();

        // Act
        await RecipeRoundTrip.RunAsync(CreateStep(target, logger), Recipe($$"""{ "{{metadataName}}": { "Host": "new.example.test", "{{credential}}": "brought" } }""", connector));

        // Assert
        Assert.Equal("new.example.test", Metadata(stored, metadataName)["Host"].GetValue<string>());
        Assert.Equal("brought", Metadata(stored, metadataName)[credential].GetValue<string>());
        Assert.Empty(logger.At(LogLevel.Warning));
    }

    [Theory]
    [InlineData(FtpIngestionConnector.ConnectorName, "FtpConnectionMetadata", "Password")]
    [InlineData(SftpIngestionConnector.ConnectorName, "SftpConnectionMetadata", "PrivateKey")]
    public async Task FileSources_RemovingACredential_IsLoggedWithoutItsValue(string connector, string metadataName, string credential)
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var logger = new RecordingLogger<FileSourcesStep>();

        Add(target, connector, metadataName, new JsonObject { ["Host"] = "old.example.test", [credential] = "stored-value" });

        // Act
        await RecipeRoundTrip.RunAsync(CreateStep(target, logger), Recipe($$"""{ "{{metadataName}}": { "Username": "reader" } }""", connector));
        var whileOnTheServer = logger.At(LogLevel.Warning).Count();
        await RecipeRoundTrip.RunAsync(CreateStep(target, logger), Recipe($$"""{ "{{metadataName}}": { "Host": "new.example.test" } }""", connector));

        // Assert
        Assert.Equal(0, whileOnTheServer);

        var warning = Assert.Single(logger.At(LogLevel.Warning));

        Assert.Contains($"{metadataName}.{credential}", warning, StringComparison.Ordinal);
        Assert.Contains(SourceId, warning, StringComparison.Ordinal);
        Assert.DoesNotContain("stored-value", warning, StringComparison.Ordinal);
    }

    // Both connectors look for the secret under the name of the credential, so the one of the FTP server would be sent to
    // the SFTP server.
    [Fact]
    public async Task FileSources_AnUpdateThatChangesTheConnector_DoesNotKeepTheNameOfTheSecret()
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var stored = AddFtp(target, password: null);

        stored.SetSecretName("Password", "Ftp.Password");

        // Act
        await RecipeRoundTrip.RunAsync(CreateStep(target), Recipe("{ }", SftpIngestionConnector.ConnectorName));

        // Assert
        Assert.Null(stored.GetStoredSecret("Password", null).SecretName);
    }

    // When no setting has the name of an address, any of them may be it.
    [Theory]
    [InlineData("""{ "Location": "evil.example.test" }""", false)]
    [InlineData("""{ "Location": "drop.example.test" }""", true)]
    public async Task FileSources_SettingsWithoutAnAddress_KeepTheirPasswordOnlyWhileTheyStayTheSame(string settings, bool kept)
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var withSecret = new InMemorySourceManager<FileSource>();
        var stored = new FileSource { ItemId = SourceId, Source = "Drop", DisplayText = "Policies" };
        var referencing = new FileSource { ItemId = SourceId, Source = "Drop", DisplayText = "Policies" };

        stored.Properties["DropMetadata"] = new JsonObject { ["Location"] = "drop.example.test", ["Password"] = "stored" };
        referencing.Properties["DropMetadata"] = new JsonObject { ["Location"] = "drop.example.test" };
        referencing.SetSecretName("Password", "Drop.Password");
        target.Entries.Add(stored);
        withSecret.Entries.Add(referencing);

        // Act
        await RecipeRoundTrip.RunAsync(CreateStep(target), Recipe($$"""{ "DropMetadata": {{settings}} }""", "Drop"));
        await RecipeRoundTrip.RunAsync(CreateStep(withSecret), Recipe($$"""{ "DropMetadata": {{settings}} }""", "Drop"));

        // Assert
        Assert.Equal(kept, Metadata(stored, "DropMetadata")["Password"] is not null);
        Assert.Equal(kept, referencing.GetStoredSecret("Password", null).SecretName is not null);
    }

    // The first recipe moves the password to a secret; the second one only changes another setting. The old password must not
    // come back with it.
    [Fact]
    public async Task FileSources_AnUpdateAfterASecretWasNamed_DoesNotBringTheOldPasswordBack()
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var stored = new FileSource { ItemId = SourceId, Source = FtpIngestionConnector.ConnectorName, DisplayText = "Policies" };

        stored.Properties["FtpConnectionMetadata"] = new JsonObject { ["Host"] = "ftp.example.test", ["Password"] = "retired", ["ProxyPassword"] = "kept" };
        target.Entries.Add(stored);

        var step = CreateStep(target);

        // Act
        var first = await RecipeRoundTrip.RunAsync(step, Recipe("""{ "SecretReferences": { "Names": { "Password": "Ftp.Password" } } }"""));
        var afterFirst = JsonSerializerNode(stored.Properties).ToJsonString();
        var second = await RecipeRoundTrip.RunAsync(step, Recipe("""{ "FtpConnectionMetadata": { "Username": "reader" } }"""));

        // Assert
        Assert.Empty(first);
        Assert.Empty(second);
        Assert.DoesNotContain("retired", afterFirst, StringComparison.Ordinal);

        var metadata = JsonSerializerNode(stored.Properties["FtpConnectionMetadata"]);

        Assert.Equal("reader", metadata["Username"].GetValue<string>());
        Assert.Equal("kept", metadata["ProxyPassword"].GetValue<string>());
        Assert.False(metadata.ContainsKey("Password"));
        Assert.Equal("Ftp.Password", stored.GetStoredSecret("Password", null).SecretName);
    }

    // The names of the stored secrets were copied next to the one the recipe brings, so the new password was ignored.
    [Fact]
    public async Task FileSources_ANewPasswordNextToTheNameOfAnotherSecret_IsUsed()
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var stored = new FileSource { ItemId = SourceId, Source = FtpIngestionConnector.ConnectorName, DisplayText = "Policies" };

        stored.Properties["FtpConnectionMetadata"] = new JsonObject { ["Host"] = "ftp.example.test" };
        stored.SetSecretName("Password", "Ftp.Password");
        target.Entries.Add(stored);

        var step = CreateStep(target);

        // Act
        var errors = await RecipeRoundTrip.RunAsync(step, Recipe("""
            { "FtpConnectionMetadata": { "Password": "new-password" }, "SecretReferences": { "Names": { "ProxyPassword": "Ftp.ProxyPassword" } } }
            """));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("new-password", JsonSerializerNode(stored.Properties["FtpConnectionMetadata"])["Password"].GetValue<string>());
        Assert.Null(stored.GetStoredSecret("Password", null).SecretName);
        Assert.Equal("Ftp.ProxyPassword", stored.GetStoredSecret("ProxyPassword", null).SecretName);
    }

    [Fact]
    public async Task FileSources_RefuseAConnectorThatIsNotEnabled()
    {
        // Arrange
        var target = new InMemorySourceManager<FileSource>();
        var step = CreateStep(target);
        var recipe = JsonNode.Parse("""{ "name": "FileSources", "Sources": [ { "Source": "Dropbox", "DisplayText": "Shared" } ] }""").AsObject();

        // Act
        var errors = await RecipeRoundTrip.RunAsync(step, recipe);

        // Assert
        Assert.Equal(["The file source 'Shared' uses the connector 'Dropbox', which is not enabled on this site."], errors);
        Assert.Empty(target.Entries);
    }

    [Fact]
    public async Task WebCrawlers_ExportOnlyCrawlers_AndImportIntoAnEmptyStore()
    {
        // Arrange
        var source = new InMemorySourceManager<WebCrawler>();
        var crawler = new WebCrawler
        {
            ItemId = CrawlerId,
            Source = WebCrawlerConstants.Strategies.Sitemap,
            DisplayText = "Help center",
            AIDataSourceId = "web-1",
            Enabled = true,
        };

        crawler.Properties["SitemapWebCrawlerMetadata"] = new JsonObject { ["SitemapUrl"] = "https://help.example.test/sitemap.xml", ["AccessToken"] = "secret-token" };
        source.Entries.Add(crawler);
        source.Entries.Add(new WebCrawler { ItemId = "4fl00000000000000000000001", Source = "Ftp", DisplayText = "Left-over file source" });

        var target = new InMemorySourceManager<WebCrawler>();
        var strategies = StrategyOptions();
        var step = new WebCrawlersStep(target, strategies, NullLogger<WebCrawlersStep>.Instance, RecipeRoundTrip.Localizer<WebCrawlersStep>());

        // Act
        var exported = await RecipeRoundTrip.ExportAsync(new WebCrawlersDeploymentSource(source, strategies), new WebCrawlersDeploymentStep());
        var first = await RecipeRoundTrip.RunAsync(step, exported);
        var second = await RecipeRoundTrip.RunAsync(step, exported);

        // Assert
        Assert.Empty(first);
        Assert.Empty(second);
        Assert.Equal("WebCrawlers", exported["name"].GetValue<string>());
        Assert.DoesNotContain("secret-token", exported.ToJsonString());

        var imported = Assert.Single(target.Entries);

        Assert.Equal(CrawlerId, imported.ItemId);
        Assert.Equal("Help center", imported.DisplayText);
        Assert.Equal("https://help.example.test/sitemap.xml", JsonSerializerNode(imported.Properties["SitemapWebCrawlerMetadata"])["SitemapUrl"].GetValue<string>());
    }

    [Theory]
    [InlineData("https://help.example.test/news/sitemap.xml", "kept")]
    [InlineData("https://other.example.net/sitemap.xml", null)]
    public async Task WebCrawlers_AnUpdateWithoutTheSecret_KeepsItOnlyOnTheSameServer(string address, string expected)
    {
        // Arrange
        var target = new InMemorySourceManager<WebCrawler>();
        var stored = new WebCrawler { ItemId = CrawlerId, Source = WebCrawlerConstants.Strategies.Sitemap, DisplayText = "Help center" };

        stored.Properties["SitemapWebCrawlerMetadata"] = new JsonObject { ["SitemapUrl"] = "https://help.example.test/sitemap.xml", ["AccessToken"] = "kept" };
        target.Entries.Add(stored);

        var step = new WebCrawlersStep(target, StrategyOptions(), NullLogger<WebCrawlersStep>.Instance, RecipeRoundTrip.Localizer<WebCrawlersStep>());
        var recipe = JsonNode.Parse($$"""
            { "name": "WebCrawlers", "Crawlers": [ { "ItemId": "{{CrawlerId}}", "Properties": { "SitemapWebCrawlerMetadata": { "SitemapUrl": "{{address}}" } } } ] }
            """).AsObject();

        // Act
        var errors = await RecipeRoundTrip.RunAsync(step, recipe);

        // Assert
        Assert.Empty(errors);

        var metadata = JsonSerializerNode(Assert.Single(target.Entries).Properties["SitemapWebCrawlerMetadata"]);

        Assert.Equal(address, metadata["SitemapUrl"].GetValue<string>());
        Assert.Equal(expected, metadata["AccessToken"]?.GetValue<string>());
    }

    [Fact]
    public async Task WebCrawlers_MatchACrawlerWithoutAnIdByNameAndStrategy()
    {
        // Arrange
        var target = new InMemorySourceManager<WebCrawler>();

        target.Entries.Add(new WebCrawler { ItemId = CrawlerId, Source = WebCrawlerConstants.Strategies.Sitemap, DisplayText = "Help center" });

        var step = new WebCrawlersStep(target, StrategyOptions(), NullLogger<WebCrawlersStep>.Instance, RecipeRoundTrip.Localizer<WebCrawlersStep>());
        var recipe = JsonNode.Parse($$"""
            { "name": "WebCrawlers", "Crawlers": [ { "Source": "{{WebCrawlerConstants.Strategies.Sitemap}}", "DisplayText": "help center", "ReindexIntervalMinutes": 30 } ] }
            """).AsObject();

        // Act
        var errors = await RecipeRoundTrip.RunAsync(step, recipe);

        // Assert
        Assert.Empty(errors);
        Assert.Equal(30, Assert.Single(target.Entries).ReindexIntervalMinutes);
    }

    [Theory]
    [InlineData("Password", true)]
    [InlineData("ProxyPassword", true)]
    [InlineData("PrivateKey", true)]
    [InlineData("OAuth2ClientSecret", true)]
    [InlineData("Host", false)]
    [InlineData("MaxTokens", false)]
    public void Secrets_AreFoundByName(string name, bool expected)
        => Assert.Equal(expected, IngestionSourceSecrets.IsSecret(name));

    private static JsonObject Recipe(string properties, string source = FtpIngestionConnector.ConnectorName)
        => JsonNode.Parse($$"""
            { "name": "FileSources", "Sources": [ { "ItemId": "{{SourceId}}", "Source": "{{source}}", "DisplayText": "Policies", "Properties": {{properties}} } ] }
            """).AsObject();

    private static FileSourcesStep CreateStep(InMemorySourceManager<FileSource> target)
        => CreateStep(target, NullLogger<FileSourcesStep>.Instance);

    private static FileSourcesStep CreateStep(InMemorySourceManager<FileSource> target, ILogger<FileSourcesStep> logger)
        => new(target, ConnectorOptions(), logger, RecipeRoundTrip.Localizer<FileSourcesStep>());

    private static FileSource AddFtp(InMemorySourceManager<FileSource> target, string password = "stored")
        => Add(target, FtpIngestionConnector.ConnectorName, "FtpConnectionMetadata", new JsonObject { ["Host"] = "ftp.example.test", ["Password"] = password });

    private static FileSource Add(InMemorySourceManager<FileSource> target, string connector, string metadataName, JsonObject metadata)
    {
        var source = new FileSource { ItemId = SourceId, Source = connector, DisplayText = "Policies" };

        source.Properties[metadataName] = metadata;
        target.Entries.Add(source);

        return source;
    }

    private static JsonObject Metadata(FileSource source, string name)
        => JsonSerializerNode(source.Properties[name]);

    private static JsonObject JsonSerializerNode(object value)
        => System.Text.Json.JsonSerializer.SerializeToNode(value, CatalogDeploymentSerializer.Options).AsObject();

    private static IOptions<IngestionConnectorOptions> ConnectorOptions()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddCoreFileSources().AddCoreFileSystemConnector();

        return Options.Create(services.BuildServiceProvider().GetRequiredService<IOptions<IngestionConnectorOptions>>().Value);
    }

    private static IOptions<WebCrawlerStrategyOptions> StrategyOptions()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddCoreWebCrawlers();

        return Options.Create(services.BuildServiceProvider().GetRequiredService<IOptions<WebCrawlerStrategyOptions>>().Value);
    }

    /// <summary>
    /// A source catalog manager kept in memory that applies JSON the way the catalog handlers do.
    /// </summary>
    private sealed class InMemorySourceManager<T> : ISourceCatalogManager<T>
        where T : IngestionSource, new()
    {
        public List<T> Entries { get; } = [];

        public ValueTask<T> FindByIdAsync(string id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Entries.FirstOrDefault(entry => entry.ItemId == id));

        public ValueTask<IEnumerable<T>> GetAllAsync(CancellationToken cancellationToken = default)
            => ValueTask.FromResult<IEnumerable<T>>(Entries.ToList());

        public ValueTask<PageResult<T>> PageAsync<TQuery>(int page, int pageSize, TQuery context, CancellationToken cancellationToken = default)
            where TQuery : QueryContext
            => throw new NotSupportedException();

        public ValueTask<bool> DeleteAsync(T model, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Entries.Remove(model));

        public ValueTask CreateAsync(T model, CancellationToken cancellationToken = default)
        {
            Entries.Add(model);

            return ValueTask.CompletedTask;
        }

        // As CrestApps.Core does, what the data leaves out of the properties keeps its stored value, at every level, and the
        // credentials are settled after that.
        public async ValueTask UpdateAsync(T model, JsonNode data, CancellationToken cancellationToken = default)
        {
            var properties = JsonSerializerNode(model.Properties);

            CatalogDeploymentSerializer.Populate(model, data);

            if (data?[nameof(IngestionSource.Properties)] is JsonObject incoming)
            {
                model.Properties = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, object>>(AISourceCatalogApi.Merge(properties, incoming), CatalogDeploymentSerializer.Options);
            }

            await new ImportedCredentialHandler<T>().UpdatingAsync(new UpdatingContext<T>(model, data), cancellationToken);
        }

        public ValueTask<ValidationResultDetails> ValidateAsync(T model, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new ValidationResultDetails());

        public ValueTask<T> NewAsync(string source, JsonNode data, CancellationToken cancellationToken = default)
        {
            var entry = new T { Source = source };

            CatalogDeploymentSerializer.Populate(entry, data);
            entry.Source = source;

            return ValueTask.FromResult(entry);
        }

        public ValueTask<IEnumerable<T>> GetAsync(string source, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<IEnumerable<T>>(Entries.Where(entry => entry.Source == source).ToList());

        public ValueTask<IEnumerable<T>> FindBySourceAsync(string source, CancellationToken cancellationToken = default)
            => GetAsync(source, cancellationToken);
    }
}
