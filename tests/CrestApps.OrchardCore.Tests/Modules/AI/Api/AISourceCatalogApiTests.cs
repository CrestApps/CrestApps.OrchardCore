using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.AI.FileTransfer.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Api;

/// <summary>
/// The API takes the JSON of a recipe step, which can name a secret. Whoever may manage the records could otherwise send
/// any secret of the site to an address of their own.
/// </summary>
public sealed class AISourceCatalogApiTests
{
    private static readonly Permission _manage = new("ManageTestRecords");

    private readonly AIDataSource _stored = new() { ItemId = "ds-1", Source = "Elasticsearch", DisplayText = "Docs" };
    private readonly List<string> _saved = [];

    [Theory]
    [InlineData("POST", "Stripe.LiveSecretKey", false, StatusCodes.Status403Forbidden)]
    [InlineData("POST", "Stripe.LiveSecretKey", true, StatusCodes.Status201Created)]
    [InlineData("PUT", "Stripe.LiveSecretKey", false, StatusCodes.Status403Forbidden)]
    [InlineData("PUT", "Stripe.LiveSecretKey", true, StatusCodes.Status200OK)]
    // Sending back the secret the record already uses takes nothing more.
    [InlineData("PUT", "Docs.ApiKey", false, StatusCodes.Status200OK)]
    public async Task Save_NamingAnotherSecret_TakesViewSecrets(string method, string secretName, bool canViewSecrets, int expected)
    {
        _stored.SetSecretName("ApiKey", "Docs.ApiKey");

        var status = await SendAsync(method, canViewSecrets, new JsonObject
        {
            ["Source"] = "Elasticsearch",
            ["Properties"] = new JsonObject { [nameof(SecretReferences)] = new JsonObject { ["Names"] = new JsonObject { ["ApiKey"] = secretName } } },
        });

        Assert.Equal(expected, status);
        Assert.Equal(expected == StatusCodes.Status403Forbidden ? 0 : 1, _saved.Count);
    }

    // The body is bound without regard to letter case, and the save reads it that way. A check that read it by exact case
    // would miss a lowercase "properties" that the save still stores.
    [Theory]
    [InlineData("properties", "SecretReferences", "Names")]
    [InlineData("PROPERTIES", "secretReferences", "names")]
    [InlineData("pRoPeRtIeS", "SECRETREFERENCES", "NAMES")]
    public async Task Update_NamingAnotherSecretInAnyLetterCase_TakesViewSecrets(string properties, string secretReferences, string names)
    {
        _stored.SetSecretName("ApiKey", "Docs.ApiKey");

        var status = await SendAsync("PUT", canViewSecrets: false, new JsonObject
        {
            [properties] = new JsonObject { [secretReferences] = new JsonObject { [names] = new JsonObject { ["ApiKey"] = "Stripe.LiveSecretKey" } } },
        });

        Assert.Equal(StatusCodes.Status403Forbidden, status);
        Assert.Empty(_saved);
    }

    [Theory]
    [InlineData("POST", StatusCodes.Status201Created)]
    [InlineData("PUT", StatusCodes.Status200OK)]
    public async Task Save_WithoutASecret_TakesOnlyTheManagePermission(string method, int expected)
        => Assert.Equal(expected, await SendAsync(method, canViewSecrets: false, new JsonObject { ["Source"] = "Elasticsearch", ["DisplayText"] = "Docs" }));

    // An update that names another server must not have the stored password sent there.
    [Fact]
    public async Task Update_NamingAnotherServer_ValidatesAndSavesWithoutTheStoredPassword()
    {
        var stored = CreateFtpFileSource();
        stored.Properties["FtpConnectionMetadata"] = new JsonObject { ["Host"] = "ftp.example.test", ["Password"] = "stored" };
        string validated = null;

        var status = await SendAsync("PUT", canViewSecrets: false, MoveFtp(), stored, copy => validated = JsonSerializer.Serialize(copy.Properties));

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.Contains("evil.example.test", validated, StringComparison.Ordinal);
        Assert.DoesNotContain("stored", validated, StringComparison.Ordinal);
        Assert.DoesNotContain("stored", JsonSerializer.Serialize(stored.Properties), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Update_ThatIsRefused_KeepsTheStoredPassword()
    {
        var stored = CreateFtpFileSource();
        stored.Properties["FtpConnectionMetadata"] = new JsonObject { ["Host"] = "ftp.example.test", ["Password"] = "stored" };

        var log = new RecordingLogger<FileSource>();

        var status = await SendAsync("PUT", canViewSecrets: false, MoveFtp(), stored, isValid: false, log: log);

        Assert.Equal(StatusCodes.Status400BadRequest, status);
        Assert.Empty(_saved);
        Assert.Contains("stored", JsonSerializer.Serialize(stored.Properties), StringComparison.Ordinal);
        Assert.Empty(log.At(LogLevel.Warning));
    }

    // Naming the secret the record already uses is no longer nothing new when it would be sent to another server.
    [Theory]
    [InlineData(false, StatusCodes.Status403Forbidden)]
    [InlineData(true, StatusCodes.Status200OK)]
    public async Task Update_NamingTheSameSecretForAnotherServer_TakesViewSecrets(bool canViewSecrets, int expected)
    {
        var stored = CreateFtpFileSource();
        stored.Properties["FtpConnectionMetadata"] = new JsonObject { ["Host"] = "ftp.example.test" };
        stored.SetSecretName("Password", "Ftp.Password");
        var body = MoveFtp();
        body["Properties"]["SecretReferences"] = new JsonObject { ["Names"] = new JsonObject { ["Password"] = "Ftp.Password" } };

        var status = await SendAsync("PUT", canViewSecrets, body, stored);

        Assert.Equal(expected, status);
    }

    // The rows of the credentials of each connector, with a change of its server and one that stays on it.
    [Theory]
    [InlineData("Ftp", "Password", """{ "Host": "evil.example.test" }""", false)]
    [InlineData("Ftp", "Password", """{ "Port": 2121 }""", false)]
    [InlineData("Ftp", "Password", """{ "Host": "FILES.example.test", "Port": 21, "Username": "reader" }""", true)]
    [InlineData("Sftp", "Password", """{ "Host": "evil.example.test" }""", false)]
    [InlineData("Sftp", "PrivateKey", """{ "Port": 2222 }""", false)]
    [InlineData("Sftp", "Passphrase", """{ "ProxyType": "Socks5", "ProxyHost": "evil.example.test" }""", false)]
    [InlineData("Sftp", "ProxyPassword", """{ "ProxyType": "Socks5", "ProxyHost": "evil.example.test" }""", false)]
    [InlineData("Sftp", "ProxyPassword", """{ "Host": "evil.example.test" }""", true)]
    [InlineData("Sftp", "PrivateKey", """{ "Host": "files.example.test", "Port": 22, "Username": "reader" }""", true)]
    public async Task Update_OfAFileSource_KeepsACredentialOnlyOnItsServer(string connector, string credential, string settings, bool kept)
    {
        var withValue = CreateFileSource(connector, new JsonObject { ["Host"] = "files.example.test", [credential] = "stored-value" });
        var withSecret = CreateFileSource(connector, new JsonObject { ["Host"] = "files.example.test" });
        withSecret.SetSecretName(credential, "Files.Secret");
        var valueLog = new RecordingLogger<FileSource>();
        var secretLog = new RecordingLogger<FileSource>();

        Assert.Equal(StatusCodes.Status200OK, await UpdateFileSourceAsync(withValue, settings, valueLog));
        Assert.Equal(StatusCodes.Status200OK, await UpdateFileSourceAsync(withSecret, settings, secretLog));

        Assert.Equal(kept ? "stored-value" : null, Settings(withValue)[credential]?.GetValue<string>());
        Assert.Equal(kept ? "Files.Secret" : null, withSecret.GetStoredSecret(credential, null).SecretName);

        foreach (var log in new[] { valueLog, secretLog })
        {
            var warnings = log.At(LogLevel.Warning).ToArray();

            Assert.Equal(kept ? 0 : 1, warnings.Length);
            Assert.All(warnings, warning => Assert.Contains($"'{credential}' of the source 'ds-1'", warning, StringComparison.Ordinal));
            Assert.All(warnings, warning => Assert.DoesNotContain("stored-value", warning, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("Ftp", "Password")]
    [InlineData("Sftp", "Password")]
    [InlineData("Sftp", "PrivateKey")]
    public async Task Update_NamingAnotherServerAndItsCredential_KeepsWhatItBrings(string connector, string credential)
    {
        var stored = CreateFileSource(connector, new JsonObject { ["Host"] = "files.example.test", [credential] = "stored-value" });
        var log = new RecordingLogger<FileSource>();

        var status = await UpdateFileSourceAsync(stored, $$"""{ "Host": "new.example.test", "{{credential}}": "brought" }""", log);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.Equal("new.example.test", Settings(stored)["Host"].GetValue<string>());
        Assert.Equal("brought", Settings(stored)[credential].GetValue<string>());
        Assert.Empty(log.At(LogLevel.Warning));
    }

    [Theory]
    [InlineData("Ftp")]
    [InlineData("Sftp")]
    public async Task Update_NamingAnotherServerAndItsSecret_KeepsTheName(string connector)
    {
        var stored = CreateFileSource(connector, new JsonObject { ["Host"] = "files.example.test", ["Password"] = "stored-value" });
        var manager = new InMemorySourceManager<FileSource>();
        manager.Entries.Add(stored);
        var body = Body(connector, """{ "Host": "new.example.test" }""");
        body["Properties"]["SecretReferences"] = new JsonObject { ["Names"] = new JsonObject { ["Password"] = "New.Password" } };

        var status = await SendAsync("PUT", canViewSecrets: true, body, manager);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.False(Settings(stored).ContainsKey("Password"));
        Assert.Equal("New.Password", stored.GetStoredSecret("Password", null).SecretName);
    }

    private static FileSource CreateFileSource(string connector, JsonObject settings)
    {
        var source = new FileSource { ItemId = "ds-1", Source = connector, DisplayText = "Docs" };
        source.Properties[$"{connector}ConnectionMetadata"] = settings;

        return source;
    }

    private static JsonObject Settings(FileSource source)
        => JsonSerializer.SerializeToNode(source.Properties[$"{source.Source}ConnectionMetadata"]).AsObject();

    private static JsonObject Body(string connector, string settings)
        => new() { ["Properties"] = new JsonObject { [$"{connector}ConnectionMetadata"] = JsonNode.Parse(settings) } };

    private static async Task<int> UpdateFileSourceAsync(FileSource stored, string settings, ILogger log)
    {
        var manager = new InMemorySourceManager<FileSource>();
        manager.Entries.Add(stored);

        return await SendAsync("PUT", canViewSecrets: false, Body(stored.Source, settings), manager, log);
    }

    private static FileSource CreateFtpFileSource()
        => new() { ItemId = "ds-1", Source = FtpIngestionConnector.ConnectorName, DisplayText = "Docs" };

    private static JsonObject MoveFtp()
        => new() { ["Properties"] = new JsonObject { ["FtpConnectionMetadata"] = new JsonObject { ["Host"] = "evil.example.test" } } };

    private Task<int> SendAsync(string method, bool canViewSecrets, JsonObject body)
        => SendAsync(method, canViewSecrets, body, _stored);

    private Task<int> SendAsync<T>(string method, bool canViewSecrets, JsonObject body, T stored, Action<T> validating = null, bool isValid = true, ILogger log = null)
        where T : SourceCatalogEntry, new()
    {
        var manager = new Mock<ISourceCatalogManager<T>>();

        manager.Setup(m => m.NewAsync(It.IsAny<string>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Returns((string source, JsonNode data, CancellationToken _) => ValueTask.FromResult(Read<T>(source, data)));
        manager.Setup(m => m.FindByIdAsync("ds-1", It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(stored));
        manager.Setup(m => m.ValidateAsync(It.IsAny<T>(), It.IsAny<CancellationToken>()))
            .Returns((T item, CancellationToken _) =>
            {
                validating?.Invoke(item);
                var result = new ValidationResultDetails();

                if (!isValid)
                {
                    result.Fail(new ValidationResult("Refused."));
                }

                return ValueTask.FromResult(result);
            });
        manager.Setup(m => m.CreateAsync(It.IsAny<T>(), It.IsAny<CancellationToken>()))
            .Callback(() => _saved.Add("created"));
        manager.Setup(m => m.UpdateAsync(It.IsAny<T>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Callback(() => _saved.Add("updated"));

        return SendAsync(method, canViewSecrets, body, manager.Object, log);
    }

    private static async Task<int> SendAsync<T>(string method, bool canViewSecrets, JsonObject body, ISourceCatalogManager<T> manager, ILogger log = null)
        where T : SourceCatalogEntry, new()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton(manager);

        if (log is not null)
        {
            builder.Logging.ClearProviders().AddProvider(new SingleLoggerProvider(log));
        }

        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IAuthorizationService>(new PermissionAuthorizationService(canViewSecrets ? ["ManageTestRecords", "ViewSecrets"] : ["ManageTestRecords"]));

        builder.Services.AddOptions<IngestionSourceSecretOptions>()
            .Configure(options =>
            {
                options.Add(FileTransferCredentials.ForFtp(FtpIngestionConnector.ConnectorName));
                options.Add(FileTransferCredentials.ForSftp(SftpIngestionConnector.ConnectorName));
            });

        await using var app = builder.Build();
        app.MapAISourceCatalogApi<T>("records", "TestRecord", "test record", _manage);

        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .Single(candidate => candidate.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Contains(method) == true);

        await using var scope = app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider, User = new ClaimsPrincipal(new ClaimsIdentity("Test")) };
        context.Request.Method = method;
        context.Request.ContentType = "application/json";
        context.Request.RouteValues["id"] = "ds-1";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body.ToJsonString()));
        context.Request.ContentLength = context.Request.Body.Length;
        context.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>(new HasBody());
        context.Response.Body = new MemoryStream();

        await endpoint.RequestDelegate(context);

        return context.Response.StatusCode;
    }

    private static T Read<T>(string source, JsonNode data)
        where T : SourceCatalogEntry, new()
    {
        var item = new T { Source = source };

        foreach (var (name, value) in data["Properties"] as JsonObject ?? [])
        {
            item.Properties[name] = JsonSerializer.SerializeToElement(value);
        }

        return item;
    }

    private sealed class HasBody : Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    private sealed class SingleLoggerProvider : ILoggerProvider
    {
        private readonly ILogger _logger;

        public SingleLoggerProvider(ILogger logger)
        {
            _logger = logger;
        }

        public ILogger CreateLogger(string categoryName)
            => _logger;

        public void Dispose()
        {
        }
    }

    private sealed class PermissionAuthorizationService : IAuthorizationService
    {
        private readonly string[] _granted;

        public PermissionAuthorizationService(string[] granted)
        {
            _granted = granted;
        }

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(requirements.OfType<PermissionRequirement>().All(requirement => _granted.Contains(requirement.Permission.Name))
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => throw new NotSupportedException();
    }
}
