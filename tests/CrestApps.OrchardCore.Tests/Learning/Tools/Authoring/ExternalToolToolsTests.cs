using System.Security.Cryptography;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Lti;
using CrestApps.OrchardCore.Learning.Lti.AITools;
using CrestApps.OrchardCore.Learning.Lti.Core.Indexes;
using CrestApps.OrchardCore.Learning.Lti.Core.Launch;
using CrestApps.OrchardCore.Learning.Lti.Core.Services;
using CrestApps.OrchardCore.Learning.Lti.Handlers;
using CrestApps.OrchardCore.Learning.Lti.Models;
using CrestApps.OrchardCore.Learning.Lti.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Moq;
using OrchardCore.OpenId.Abstractions.Managers;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Authoring;

/// <summary>
/// The external tool tools act as the External tools pages do: with Manage external tools, the tool handler's checks,
/// the tool's OpenID application written on save and removed on delete, and never the subject salt.
/// </summary>
public sealed class ExternalToolToolsTests
{
    private static readonly string _manage = LearningLtiPermissions.ManageExternalTools.Name;

    [Fact]
    public async Task Tools_RefuseSomeoneWhoIsNotSignedIn_OrLacksManageExternalTools()
    {
        // Arrange
        var (harness, _) = await CreateAsync();
        await using var _ = harness;

        // Act
        var results = new List<object>();

        foreach (var tool in new Microsoft.Extensions.AI.AIFunction[] { new ListExternalToolsTool(), new SaveExternalToolTool(), new DeleteExternalToolTool() })
        {
            results.Add(await InvokeAsync(harness, tool, Anonymous, new() { ["tool"] = "x", ["name"] = "Quiz app" }));
            results.Add(await InvokeAsync(harness, tool, User("eve"), new() { ["tool"] = "x", ["name"] = "Quiz app" }));
        }

        var stored = await harness.RunAsync(services => services.GetRequiredService<IExternalToolManager>().GetAllAsync().AsTask(), commit: false);

        // Assert
        Assert.Equal(3, results.Count(result => Equals(result, LearningToolBase.SignInRequired)));
        Assert.Equal(3, results.Count(result => Equals(result, LearningToolBase.Denied(LearningLtiPermissions.ManageExternalTools))));
        Assert.Empty(stored);
    }

    [Fact]
    public async Task SaveListAndDeleteExternalTool_RegisterTheToolWithItsApplication_NeverShowTheSalt_AndRemoveBoth()
    {
        // Arrange
        var (harness, applications) = await CreateAsync();
        await using var _ = harness;
        var admin = User("admin", _manage);

        // Act
        var invalid = await InvokeAsync(harness, new SaveExternalToolTool(), admin, new() { ["name"] = "Quiz app", ["clientId"] = "quiz", ["loginInitiationUrl"] = "http://quiz.example.com/login" });
        var saved = Parse(await InvokeAsync(harness, new SaveExternalToolTool(), admin, new()
        {
            ["name"] = "Quiz app",
            ["clientId"] = "quiz",
            ["loginInitiationUrl"] = "https://quiz.example.com/login",
            ["targetLinkUri"] = "https://quiz.example.com/launch",
            ["jwksUrl"] = "https://quiz.example.com/jwks",
            ["redirectUris"] = new[] { "https://quiz.example.com/launch" },
            ["privacyLevel"] = "Name",
            ["allowGrades"] = true,
        }));
        var renamed = Parse(await InvokeAsync(harness, new SaveExternalToolTool(), admin, new() { ["tool"] = "Quiz app", ["enabled"] = false, ["redirectUris"] = new[] { "https://quiz.example.com/launch" } }));
        var listed = await InvokeAsync(harness, new ListExternalToolsTool(), admin);
        var stored = Assert.Single(await harness.RunAsync(services => services.GetRequiredService<IExternalToolManager>().GetAllAsync().AsTask(), commit: false));
        var deleted = Parse(await InvokeAsync(harness, new DeleteExternalToolTool(), admin, new() { ["tool"] = stored.ItemId }));
        var remaining = await harness.RunAsync(services => services.GetRequiredService<IExternalToolManager>().GetAllAsync().AsTask(), commit: false);

        // Assert
        Assert.StartsWith("Nothing was saved", Assert.IsType<string>(invalid), StringComparison.Ordinal);
        Assert.Equal("The tool is registered. Give it the platform details below.", saved.GetProperty("message").GetString());
        Assert.Equal("https://site.example.com", saved.GetProperty("platform").GetProperty("issuer").GetString());
        Assert.Equal("Name", saved.GetProperty("tool").GetProperty("privacyLevel").GetString());
        Assert.False(renamed.GetProperty("tool").GetProperty("enabled").GetBoolean());
        Assert.False(stored.Enabled);
        Assert.True(stored.AllowGrades);
        Assert.False(string.IsNullOrEmpty(stored.SubjectSalt));
        Assert.DoesNotContain(stored.SubjectSalt, Assert.IsType<string>(listed), StringComparison.Ordinal);
        Assert.Contains("Quiz app", (string)listed, StringComparison.Ordinal);
        Assert.Contains(applications.Invocations, invocation => invocation.Method.Name == "CreateAsync");
        Assert.StartsWith("The tool is deleted", deleted.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Empty(remaining);
    }

    [Fact]
    public async Task SaveExternalTool_RefusedChange_IsNotSavedByALaterChangeInTheSameMessage()
    {
        // Arrange
        var (harness, _) = await CreateAsync();
        await using var _ = harness;
        var admin = User("admin", _manage);

        await InvokeAsync(harness, new SaveExternalToolTool(), admin, NewTool("Reading app", "reading"));

        var id = Parse(await InvokeAsync(harness, new SaveExternalToolTool(), admin, NewTool("Quiz app", "quiz"))).GetProperty("tool").GetProperty("id").GetString();

        // Act: both calls run in one scope, as the tool calls of one chat message do.
        var (refused, saved) = await harness.RunAsync(async services =>
        {
            services.GetRequiredService<TestUserAccessor>().User = admin;

            var redirectUris = new[] { "https://quiz.example.com/launch" };
            var first = await new SaveExternalToolTool().InvokeAsync(new AIFunctionArguments { ["tool"] = id, ["allowGrades"] = false, ["clientId"] = "reading", ["redirectUris"] = redirectUris, Services = services }, TestContext.Current.CancellationToken);
            var second = await new SaveExternalToolTool().InvokeAsync(new AIFunctionArguments { ["tool"] = id, ["description"] = "Weekly quizzes", ["redirectUris"] = redirectUris, Services = services }, TestContext.Current.CancellationToken);

            return (first, second);
        });
        var stored = await harness.RunAsync(services => services.GetRequiredService<IExternalToolManager>().FindByIdAsync(id).AsTask(), commit: false);

        // Assert
        Assert.StartsWith("Nothing was saved: Another external tool uses this client ID.", Assert.IsType<string>(refused), StringComparison.Ordinal);
        Assert.Equal("The tool is updated.", Parse(saved).GetProperty("message").GetString());
        Assert.Equal(("quiz", true, "Weekly quizzes"), (stored.ClientId, stored.AllowGrades, stored.Description));
    }

    [Fact]
    public async Task SaveAndDeleteExternalTool_AskWhichOne_WhenTwoToolsShareTheName()
    {
        // Arrange
        var (harness, _) = await CreateAsync();
        await using var _ = harness;
        var admin = User("admin", _manage);
        var first = Parse(await InvokeAsync(harness, new SaveExternalToolTool(), admin, NewTool("Zoom", "zoom-1"))).GetProperty("tool").GetProperty("id").GetString();
        var second = Parse(await InvokeAsync(harness, new SaveExternalToolTool(), admin, NewTool("Zoom", "zoom-2"))).GetProperty("tool").GetProperty("id").GetString();

        // Act
        var saved = Assert.IsType<string>(await InvokeAsync(harness, new SaveExternalToolTool(), admin, new() { ["tool"] = "zoom", ["enabled"] = false }));
        var deleted = Assert.IsType<string>(await InvokeAsync(harness, new DeleteExternalToolTool(), admin, new() { ["tool"] = "zoom" }));
        var stored = await harness.RunAsync(services => services.GetRequiredService<IExternalToolManager>().GetAllAsync().AsTask(), commit: false);

        // Assert
        Assert.StartsWith("Nothing was saved: 2 external tools are named 'zoom'.", saved, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was deleted: 2 external tools are named 'zoom'.", deleted, StringComparison.Ordinal);
        Assert.All(new[] { first, second, "zoom-1", "zoom-2" }, value => Assert.Contains(value, deleted, StringComparison.Ordinal));
        Assert.Equal(2, stored.Count(tool => tool.Enabled));
    }

    [Fact]
    public void Startup_RegistersTheThreeToolsOnExternalTools_WithApprovalOnSaveAndDelete()
    {
        // Act
        var tools = GetTools(typeof(AIToolsStartup));
        var features = GetFeatures(typeof(AIToolsStartup));

        // Assert
        Assert.Equal([DeleteExternalToolTool.TheName, ListExternalToolsTool.TheName, SaveExternalToolTool.TheName], tools.Keys.Order(StringComparer.Ordinal));
        Assert.False(tools[ListExternalToolsTool.TheName].RequiresApproval);
        Assert.True(tools[SaveExternalToolTool.TheName].RequiresApproval);
        Assert.True(tools[DeleteExternalToolTool.TheName].RequiresApproval);
        Assert.All(tools.Values, tool => Assert.True(tool.IsSelectable()));
        Assert.Equal(LtiConstants.Features.ExternalTools, features.Feature);
        Assert.Contains(AIFeatureIds.Agent, features.Required);
    }

    private static Dictionary<string, object> NewTool(string name, string clientId)
        => new()
        {
            ["name"] = name,
            ["clientId"] = clientId,
            ["loginInitiationUrl"] = "https://quiz.example.com/login",
            ["targetLinkUri"] = "https://quiz.example.com/launch",
            ["jwksUrl"] = "https://quiz.example.com/jwks",
            ["redirectUris"] = new[] { "https://quiz.example.com/launch" },
            ["allowGrades"] = true,
        };

    private static async Task<(CalendarTestHarness Harness, Mock<IOpenIdApplicationManager> Applications)> CreateAsync()
    {
        var applications = new Mock<IOpenIdApplicationManager>();
        var directory = new Mock<ILtiToolDirectory>();
        directory
            .Setup(tools => tools.GetSigningKeysAsync(It.IsAny<ExternalTool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new RsaSecurityKey(RSA.Create(2048)) { KeyId = "k1" }]);
        var platform = new Mock<ILtiPlatform>();
        platform.Setup(lti => lti.GetAsync()).ReturnsAsync(new LtiPlatformInfo { Issuer = "https://site.example.com" });

        var (harness, _, _) = await LearningTestHarness.CreateAsync(
            services =>
            {
                AddToolServices(services);
                services.AddScoped<IExternalToolStore, ExternalToolStore>();
                services.AddScoped<IExternalToolManager, ExternalToolManager>();
                services.AddScoped<ICatalogEntryHandler<ExternalTool>, ExternalToolHandler>();
                services.AddScoped<ExternalToolClients>();
                services.AddScoped<ExternalToolEditor>();
                services.AddSingleton(applications.Object);
                services.AddSingleton(directory.Object);
                services.AddSingleton(platform.Object);
                services.AddSingleton(Mock.Of<IHostEnvironment>());
            },
            LtiIndexSchema.CreateAsync,
            [new ExternalToolIndexProvider()],
            [LtiConstants.CollectionName]);

        return (harness, applications);
    }
}
