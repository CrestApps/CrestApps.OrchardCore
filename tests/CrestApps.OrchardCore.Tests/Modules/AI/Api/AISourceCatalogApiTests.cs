using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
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

    [Theory]
    [InlineData("POST", """{"Source":"Elasticsearch","Properties":null}""")]
    [InlineData("PUT", """{"properties":[]}""")]
    [InlineData("POST", """{"Source":"Elasticsearch","Properties":{"A":{"Key":"1","key":"2"}}}""")]
    [InlineData("PUT", """{"Properties":{"A":{"Key":"1","key":"2"}}}""")]
    [InlineData("PUT", """{"Properties":{"A":{"Key":"1","Key":"2"}}}""")]
    [InlineData("POST", """{"Source":"Elasticsearch","source":"Mongo"}""")]
    public async Task Save_JsonThatCanBeReadInTwoWays_IsRefused(string method, string body)
    {
        Assert.Equal(StatusCodes.Status400BadRequest, await SendAsync(method, canViewSecrets: true, JsonNode.Parse(body).AsObject()));
        Assert.Empty(_saved);
    }

    // The caller never sees the stored password, so it must not have it sent to a server of its own.
    [Fact]
    public async Task Update_NamingAnotherServer_IsRefusedUntilItBringsThePassword()
    {
        var stored = CreateFtpFileSource();
        stored.Properties["FtpConnectionMetadata"] = new JsonObject { ["Host"] = "ftp.example.test", ["Password"] = "stored" };
        string validated = null;

        var refused = await SendAsync("PUT", canViewSecrets: true, MoveFtp(), stored, copy => validated = JsonSerializer.Serialize(copy.Properties));

        Assert.Equal(StatusCodes.Status400BadRequest, refused);
        Assert.Null(validated);
        Assert.Empty(_saved);
        Assert.Contains("stored", JsonSerializer.Serialize(stored.Properties), StringComparison.Ordinal);

        var body = MoveFtp();
        body["Properties"]["FtpConnectionMetadata"]["Password"] = "entered-again";

        Assert.Equal(StatusCodes.Status200OK, await SendAsync("PUT", canViewSecrets: false, body, stored, copy => validated = JsonSerializer.Serialize(copy.Properties)));
        Assert.Contains("evil.example.test", validated, StringComparison.Ordinal);
        Assert.Contains("entered-again", validated, StringComparison.Ordinal);
        Assert.DoesNotContain("stored", validated, StringComparison.Ordinal);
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

    private static FileSource CreateFtpFileSource()
        => new() { ItemId = "ds-1", Source = FtpIngestionConnector.ConnectorName, DisplayText = "Docs" };

    private static JsonObject MoveFtp()
        => new() { ["Properties"] = new JsonObject { ["FtpConnectionMetadata"] = new JsonObject { ["Host"] = "evil.example.test" } } };

    private Task<int> SendAsync(string method, bool canViewSecrets, JsonObject body)
        => SendAsync(method, canViewSecrets, body, _stored);

    private async Task<int> SendAsync<T>(string method, bool canViewSecrets, JsonObject body, T stored, Action<T> validating = null)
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

                return ValueTask.FromResult(new ValidationResultDetails());
            });
        manager.Setup(m => m.CreateAsync(It.IsAny<T>(), It.IsAny<CancellationToken>()))
            .Callback(() => _saved.Add("created"));
        manager.Setup(m => m.UpdateAsync(It.IsAny<T>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Callback(() => _saved.Add("updated"));

        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton(manager.Object);
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IAuthorizationService>(new PermissionAuthorizationService(canViewSecrets ? ["ManageTestRecords", "ViewSecrets"] : ["ManageTestRecords"]));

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
