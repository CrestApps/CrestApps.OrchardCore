using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.DataPipelines;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.DataPipelines;
using OrchardCore.DataPipelines.Models;
using OrchardCore.DataPipelines.Services;
using OrchardCore.DataPipelines.Steps;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Agent;

/// <summary>
/// The data pipeline tools: a run queued in the current reply is never read while it can't have started, the step types
/// give their settings without their secrets, and a draft the model writes never takes a secret and keeps the ones the
/// step already has.
/// </summary>
public sealed class DataPipelineToolBehaviorTests
{
    [Fact]
    public async Task GetDataPipelineRun_RefusesToReadARunQueuedInThisReply_AndHandsBackItsLink()
    {
        // Arrange
        using var services = Services(configure: services => services.AddSingleton(Manager()));
        services.GetRequiredService<QueuedDataPipelineRuns>().Add("run1");

        // Act
        var result = Parse(await InvokeAsync(new GetDataPipelineRunTool(), services, new() { ["runId"] = "run1" }));

        // Assert
        Assert.Equal("run1", result.GetProperty("runId").GetString());
        Assert.Equal("Queued", result.GetProperty("status").GetString());
        Assert.StartsWith("This run was queued in this reply and starts only once the reply ends", result.GetProperty("note").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void QueuedDataPipelineRuns_KnowsOnlyTheRunsQueuedInTheScope()
    {
        // Arrange
        var queued = new QueuedDataPipelineRuns();

        // Act
        queued.Add("run1");
        queued.Add(null);

        // Assert
        Assert.True(queued.Contains("run1"));
        Assert.False(queued.Contains("run2"));
        Assert.False(queued.Contains(null));
    }

    [Fact]
    public async Task DataPipelineTool_RefusesSomeoneWhoIsNotSignedIn_AndSaysWhenTheFeatureIsOff()
    {
        // Arrange
        using var anonymous = Services(signedIn: false, configure: services => services.AddSingleton(Manager()));
        using var featureOff = Services();

        // Act
        var refused = await InvokeAsync(new GetDataPipelineRunTool(), anonymous, new() { ["runId"] = "run1" });
        var off = await InvokeAsync(new GetDataPipelineRunTool(), featureOff, new() { ["runId"] = "run1" });

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, refused);
        Assert.Equal("Nothing was done: the Data Pipelines feature is off on this site.", off);
    }

    [Fact]
    public async Task ListDataPipelineStepTypes_GivesTheSettingsOfAStepType_WithoutItsSecrets()
    {
        // Arrange
        var email = DataPipelineStepTypeDescriptor.Create<SendByEmailStep>();
        var webApi = DataPipelineStepTypeDescriptor.Create<SendToWebApiStep>();
        using var services = Services(configure: services => services.Configure<DataPipelineStepTypeOptions>(options => options.Add(email).Add(webApi)));

        // Act
        var emailSettings = Parse(await InvokeAsync(new ListDataPipelineStepTypesTool(), services, new() { ["stepType"] = email.Name }));
        var webApiSettings = Parse(await InvokeAsync(new ListDataPipelineStepTypesTool(), services, new() { ["stepType"] = webApi.Name }));
        var unknown = await InvokeAsync(new ListDataPipelineStepTypesTool(), services, new() { ["stepType"] = "Teleport" });

        // Assert
        Assert.Equal(nameof(SendByEmailStepSettings), emailSettings.GetProperty("settingsName").GetString());
        Assert.All(new[] { "To", "Cc", "Subject", "Body" }, name => Assert.Contains(name, SettingNames(emailSettings)));
        Assert.True(emailSettings.GetProperty("example").GetProperty("properties").TryGetProperty(nameof(SendByEmailStepSettings), out _));
        Assert.Equal(nameof(SendToWebApiStepSettings), webApiSettings.GetProperty("settingsName").GetString());
        Assert.Contains("Url", SettingNames(webApiSettings));
        Assert.DoesNotContain(SettingNames(webApiSettings), name => name.StartsWith("Protected", StringComparison.Ordinal));
        Assert.Equal("There is no step type 'Teleport'. listDataPipelineStepTypes lists them.", unknown);
    }

    [Fact]
    public void ReadDefinition_RefusesAStepThatGivesASecret_AndKeepsTheSecretsTheStepAlreadyHas()
    {
        // Arrange
        var webApi = DataPipelineStepTypeDescriptor.Create<SendToWebApiStep>();
        var stepTypes = new Mock<IDataPipelineStepTypeManager>();
        stepTypes.Setup(manager => manager.GetDescriptor(webApi.Name)).Returns(webApi);
        using var services = Services(configure: services => services.AddSingleton(stepTypes.Object));
        var stored = new DataPipelineStep { StepId = "upload", Type = webApi.Name };
        DataPipelineStepSettings.Set(stored, new SendToWebApiStepSettings { Url = "https://old.example.test/files", ProtectedPassword = "s3cret" });
        var current = new DataPipelineDefinition { Steps = [stored], Connections = [] };

        // Act
        var (_, secretProblems) = DataPipelineToolSupport.ReadDefinition(services, Steps(webApi.Name, new JsonObject { ["Url"] = "https://example.test/files", ["ProtectedPassword"] = "typed in the chat" }), [], current);
        var (_, camelCaseSecretProblems) = DataPipelineToolSupport.ReadDefinition(services, Steps(webApi.Name, new JsonObject { ["url"] = "https://example.test/files", ["protectedToken"] = "typed in the chat" }, "properties"), [], current);
        var (definition, problems) = DataPipelineToolSupport.ReadDefinition(services, Steps(webApi.Name, new JsonObject { ["Url"] = "https://example.test/files" }), [], current);
        var settings = DataPipelineStepSettings.Get<SendToWebApiStepSettings>(Assert.Single(definition.Steps));

        // Assert
        Assert.Contains(secretProblems, problem => problem.Contains("gives a password or key", StringComparison.Ordinal));
        Assert.Contains(camelCaseSecretProblems, problem => problem.Contains("gives a password or key", StringComparison.Ordinal));
        Assert.Empty(problems);
        Assert.Equal("https://example.test/files", settings.Url);
        Assert.Equal("s3cret", settings.ProtectedPassword);
    }

    private static JsonArray Steps(string type, JsonObject settings, string propertiesName = "Properties")
        =>
        [
            new JsonObject
            {
                ["StepId"] = "upload",
                ["Type"] = type,
                [propertiesName] = new JsonObject { [nameof(SendToWebApiStepSettings)] = settings },
            },
        ];

    private static string[] SettingNames(JsonElement result)
        => [.. result.GetProperty("settings").EnumerateArray().Select(setting => setting.GetProperty("name").GetString())];

    // The managers are built with doubles: the tools under test never reach their store.
    private static DataPipelineManager Manager()
        => new(Mock.Of<global::YesSql.ISession>(), Mock.Of<global::OrchardCore.Entities.IIdGenerator>(), Mock.Of<IClock>(), null, [], NullLogger<DataPipelineManager>.Instance);

    private static ServiceProvider Services(bool signedIn = true, Action<IServiceCollection> configure = null)
    {
        var services = new ServiceCollection();
        var user = signedIn
            ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "admin"), new Claim(ClaimTypes.Name, "admin")], "Test"))
            : new ClaimsPrincipal(new ClaimsIdentity());
        var authorization = new Mock<IAuthorizationService>();

        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());
        // HttpContextAccessor keeps its context in a static AsyncLocal shared by every instance: a double keeps each
        // provider's own caller.
        services.AddSingleton(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == new DefaultHttpContext { User = user }));
        services.AddSingleton(authorization.Object);
        services.AddScoped<QueuedDataPipelineRuns>();
        configure?.Invoke(services);

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = false });
    }

    private static async Task<object> InvokeAsync(AIFunction tool, IServiceProvider services, Dictionary<string, object> arguments)
        => await tool.InvokeAsync(new AIFunctionArguments(arguments) { Services = services }, TestContext.Current.CancellationToken);

    private static JsonElement Parse(object result)
        => JsonElement.Parse(result is JsonElement element ? element.GetRawText() : Assert.IsType<string>(result));
}
