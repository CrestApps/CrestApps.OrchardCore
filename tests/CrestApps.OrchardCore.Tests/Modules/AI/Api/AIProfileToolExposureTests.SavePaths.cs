using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.ViewModels;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.Drivers;
using CrestApps.OrchardCore.AI.Endpoints.Api;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.AI.Workflows.Drivers;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using OrchardCore.Security;
using OrchardCore.Workflows.Activities;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Api;

/// <summary>
/// Round 5 (SEC-A3): the rule that a profile doesn't save with a tool that people who can use it may not use held in the
/// tools editor and the profiles API for the session tools only. It now covers the post-session tools, visitors who chat
/// through a browser key, the AI profile recipe steps (refused before anything is written), restoring a version, and the
/// browser key editor; and the workflow AI completion task saves only the tools its editor may use.
/// </summary>
public sealed partial class AIProfileToolExposureTests
{
    [Fact]
    public async Task Create_RefusesAPostSessionToolThatVisitorsCanReach()
    {
        // Arrange: the Anonymous role may query the public profile; the tool runs once the conversation ends.
        using var provider = Services(new Role { RoleName = OrchardCoreConstants.Roles.Anonymous, RoleClaims = [Grant("QueryAIProfile_public")] });
        var manager = Manager();
        var body = new JsonObject
        {
            ["Name"] = "public",
            ["Settings"] = new JsonObject
            {
                [nameof(AIProfilePostSessionSettings)] = new JsonObject
                {
                    [nameof(AIProfilePostSessionSettings.ToolNames)] = new JsonArray("sendEmail"),
                },
            },
        };

        // Act
        var result = await AIProfilesApiEndpoints.CreateAsync(body, Context(provider), Allow(), manager.Object, Evaluator(), Instances());

        // Assert
        var problem = Assert.IsType<ValidationProblem>(result.Result);
        Assert.Contains(problem.ProblemDetails.Errors["tools"], error => error.Contains("sendEmail", StringComparison.Ordinal));
        manager.Verify(m => m.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Restore_RefusesAVersionWhoseToolVisitorsCanNowReach_AndLeavesTheProfileAsItIs()
    {
        // Arrange: the version was saved before visitors could use the profile.
        using var provider = Services(new Role { RoleName = OrchardCoreConstants.Roles.Anonymous, RoleClaims = [Grant("QueryAIProfile_public")] });
        var profile = new AIProfile { ItemId = "p1", Name = "public", DisplayText = "Now" };
        var snapshot = new AIProfile { ItemId = "p1", Name = "public", DisplayText = "Then" };
        snapshot.Put(new FunctionInvocationMetadata { Names = ["sendEmail"] });
        var versions = new Mock<IAIProfileVersionStore>();
        versions.Setup(store => store.FindByIdAsync("v1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIProfileVersion { ItemId = "v1", ProfileId = "p1", Version = 1, Snapshot = snapshot });
        var manager = Manager();
        manager.Setup(m => m.FindByIdAsync("p1", It.IsAny<CancellationToken>())).ReturnsAsync(profile);

        // Act
        var result = await AIProfilesApiEndpoints.RestoreAsync("p1", "v1", Context(provider), Allow(), manager.Object, versions.Object);

        // Assert
        Assert.IsType<ValidationProblem>(result.Result);
        Assert.Equal("Now", profile.DisplayText);
        manager.Verify(m => m.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Validator_CountsABrowserKeyThatNamesTheProfile()
    {
        // Arrange: no role may use the profile, but a browser key names it, and its callers aren't signed in.
        var keys = new Mock<IAIApiKeyStore>();
        keys.Setup(store => store.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new AIApiKey { Name = "Web site", Kind = AIApiKeyKind.Browser, Enabled = true, AllowedProfileIds = ["p1"] },
            new AIApiKey { Name = "Turned off", Kind = AIApiKeyKind.Browser, Enabled = false, AllowedProfileIds = ["p1"] },
        ]);
        using var provider = Services(keys.Object, new Role { RoleName = OrchardCoreConstants.Roles.Anonymous });
        var profile = new AIProfile { ItemId = "p1", Name = "embedded" };
        profile.Put(new FunctionInvocationMetadata { Names = ["sendEmail", "listTimeZones"] });
        var validator = provider.CreateScope().ServiceProvider.GetRequiredService<AIProfileToolExposureValidator>();

        // Act
        var issues = await validator.ValidateAsync(profile);

        // Assert
        var issue = Assert.Single(issues);
        Assert.Equal("Web site", issue.BrowserKey);
        Assert.Equal("sendEmail", issue.ToolName);
        Assert.Contains("browser key", validator.Describe(issue).Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AIProfileStep_RefusesANewProfileVisitorsCanUse_WithAToolThatNeedsAPermission()
    {
        // Arrange
        using var provider = Services(new Role { RoleName = OrchardCoreConstants.Roles.Anonymous, RoleClaims = [Grant("QueryAIProfile_public")] });
        var manager = Manager();
        var context = RecipeContext(AIProfileStep.StepKey, "Profiles", Body("public", "sendEmail"));

        // Act
        await ExecuteAsync(new AIProfileStep(manager.Object, Validator(provider), new PassThroughStringLocalizer<AIProfileStep>()), context);

        // Assert
        Assert.Contains(context.Errors, error => error.Contains("sendEmail", StringComparison.Ordinal));
        manager.Verify(m => m.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AIProfileStep_RefusesAnUpdateThatGivesVisitorsATool_BeforeItIsSaved()
    {
        // Arrange
        using var provider = Services(new Role { RoleName = OrchardCoreConstants.Roles.Anonymous, RoleClaims = [Grant("QueryAIProfile_public")] });
        var existing = new AIProfile { ItemId = "p1", Name = "public" };
        var manager = Manager();
        manager.Setup(m => m.FindByIdAsync("p1", It.IsAny<CancellationToken>())).ReturnsAsync(existing);
        var entry = Body("public", "sendEmail");
        entry["ItemId"] = "p1";
        var context = RecipeContext(AIProfileStep.StepKey, "Profiles", entry);

        // Act
        await ExecuteAsync(new AIProfileStep(manager.Object, Validator(provider), new PassThroughStringLocalizer<AIProfileStep>()), context);

        // Assert
        Assert.Contains(context.Errors, error => error.Contains("sendEmail", StringComparison.Ordinal));
        Assert.Empty(existing.GetOrCreate<FunctionInvocationMetadata>().Names ?? []);
        manager.Verify(m => m.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAIProfileFromTemplateStep_RefusesAProfileVisitorsCanUse_BeforeItIsSaved()
    {
        // Arrange
        using var provider = Services(new Role { RoleName = OrchardCoreConstants.Roles.Anonymous, RoleClaims = [Grant("QueryAIProfile_public")] });
        var manager = Manager();
        var templates = new Mock<INamedSourceCatalogManager<AIProfileTemplate>>();
        templates.Setup(m => m.FindByIdAsync("template", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AIProfileTemplate { ItemId = "template", Name = "template", Source = AITemplateSources.Profile });
        var step = new CreateAIProfileFromTemplateStep(
            manager.Object,
            templates.Object,
            [],
            Validator(provider),
            NullLogger<CreateAIProfileFromTemplateStep>.Instance,
            new PassThroughStringLocalizer<CreateAIProfileFromTemplateStep>());
        var entry = Body("public", "sendEmail");
        entry["TemplateId"] = "template";
        var context = RecipeContext(CreateAIProfileFromTemplateStep.StepKey, "Profiles", entry);

        // Act
        await ExecuteAsync(step, context);

        // Assert
        Assert.Contains(context.Errors, error => error.Contains("sendEmail", StringComparison.Ordinal));
        manager.Verify(m => m.UpdateAsync(It.IsAny<AIProfile>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
        manager.Verify(m => m.CreateAsync(It.IsAny<AIProfile>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task BrowserKeyEditor_RefusesAProfileWithAToolThatNeedsASignedInCaller()
    {
        // Arrange: the editor may chat with the profile, but people who chat through the key aren't signed in.
        using var provider = Services(new Role { RoleName = OrchardCoreConstants.Roles.Anonymous });
        var profile = new AIProfile { ItemId = "p1", Name = "embedded", DisplayText = "Embedded" };
        profile.Put(new FunctionInvocationMetadata { Names = ["sendEmail"] });
        var manager = Manager();
        manager.Setup(m => m.FindByIdAsync("p1", It.IsAny<CancellationToken>())).ReturnsAsync(profile);
        var driver = new AIApiKeyDisplayDriver(
            Mock.Of<global::OrchardCore.Security.Services.IRoleService>(),
            manager.Object,
            Mock.Of<ILocalClock>(),
            new HttpContextAccessor { HttpContext = Context(provider) },
            Allow(),
            Validator(provider),
            new PassThroughStringLocalizer<AIApiKeyDisplayDriver>());
        var updater = new PostedUpdater(new AIApiKeyViewModel
        {
            Name = "Web site",
            Kind = AIApiKeyKind.Browser,
            Enabled = true,
            AllowedOrigins = "https://www.example.com",
            AllowedProfileIds = ["p1"],
        });

        // Act
        await driver.UpdateAsync(new AIApiKey(), EditorContext(updater, isNew: true));

        // Assert
        Assert.Contains(updater.ModelState.Values.SelectMany(value => value.Errors), error => error.ErrorMessage.Contains("sendEmail", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WorkflowCompletionTools_SaveOnlyToolsTheEditorMayUse_AndKeepTheOnesTheyCannotSee()
    {
        // Arrange: the editor may use "allowed" only; the activity already had "hidden", chosen by someone else.
        var services = new ServiceCollection();
        services.AddCoreAITool<CrestApps.OrchardCore.AI.Agent.System.ListTimeZoneTool>("allowed").Selectable();
        services.AddCoreAITool<CrestApps.OrchardCore.AI.Agent.System.ListTimeZoneTool>("denied").Selectable();
        services.AddCoreAITool<CrestApps.OrchardCore.AI.Agent.System.ListTimeZoneTool>("hidden").Selectable();
        using var provider = services.BuildServiceProvider();
        var evaluator = new Mock<IAIToolAccessEvaluator>();
        evaluator.Setup(e => e.IsAuthorizedAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>()))
            .ReturnsAsync((ClaimsPrincipal _, string tool) => tool == "allowed");
        var driver = new AICompletionWithConfigToolsDisplayDriver(
            provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>(),
            evaluator.Object,
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity("Test")) } },
            new PassThroughStringLocalizer<AICompletionWithConfigToolsDisplayDriver>());
        var activity = new AICompletionWithConfigTask(null, null, null, null, NullLogger<AICompletionWithConfigTask>.Instance, new PassThroughStringLocalizer<AICompletionWithConfigTask>());
        var interaction = activity.Interaction;
        interaction.ToolNames = ["hidden"];
        activity.Interaction = interaction;
        var updater = new PostedUpdater(new EditProfileToolsViewModel
        {
            Tools = new Dictionary<string, ToolEntry[]>
            {
                ["Tools"] =
                [
                    new ToolEntry { ItemId = "allowed", IsSelected = true },
                    new ToolEntry { ItemId = "denied", IsSelected = true },
                ],
            },
        });

        // Act
        await driver.UpdateAsync(activity, EditorContext(updater, isNew: false));

        // Assert
        Assert.Equal(["allowed", "hidden"], activity.Interaction.ToolNames.Order(StringComparer.Ordinal));
    }

    private static ServiceProvider Services(IAIApiKeyStore apiKeys, params Role[] roles)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorizationCore();
        services.AddSingleton<IPermissionGrantingService, DefaultPermissionGrantingService>();
        services.AddScoped<IAuthorizationHandler, global::OrchardCore.Security.AuthorizationHandlers.PermissionHandler>();
        services.AddScoped<IAuthorizationHandler, CrestApps.OrchardCore.AI.Core.Handlers.AIProfileAuthorizationHandler>();
        services.AddSingleton<IAuthorizationHandler>(new RoleDefaultsHandler(roles));
        services.AddSingleton<global::OrchardCore.Security.Services.IRoleService>(new FakeRoleService(roles));
        services.AddSingleton(apiKeys);
        services.AddSingleton(typeof(Microsoft.Extensions.Localization.IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
        services.AddScoped<AIProfileToolExposureValidator>();
        CrestApps.OrchardCore.AI.Core.Extensions.AIToolPermissionServiceCollectionExtensions.RequireAIToolPermission(services, "sendEmail", _sendEmail);

        return services.BuildServiceProvider();
    }

    private static AIProfileToolExposureValidator Validator(IServiceProvider provider)
        => provider.CreateScope().ServiceProvider.GetRequiredService<AIProfileToolExposureValidator>();

    private static RecipeExecutionContext RecipeContext(string stepName, string entriesName, JsonObject entry)
        => new()
        {
            Name = stepName,
            Step = new JsonObject
            {
                ["name"] = stepName,
                [entriesName] = new JsonArray(entry),
            },
        };

    // A step reports what it refused through the context's errors; the executor may also turn them into an exception.
    private static async Task ExecuteAsync(IRecipeStepHandler step, RecipeExecutionContext context)
    {
        try
        {
            await step.ExecuteAsync(context);
        }
        catch (RecipeExecutionException)
        {
        }
    }

    private static UpdateEditorContext EditorContext(IUpdateModel updater, bool isNew)
        => new(Mock.Of<IShape>(), string.Empty, isNew, string.Empty, Mock.Of<IShapeFactory>(), null, updater);

    private sealed class PostedUpdater : IUpdateModel
    {
        private readonly object _posted;

        public PostedUpdater(object posted)
        {
            _posted = posted;
        }

        public ModelStateDictionary ModelState { get; } = new();

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model)
            where TModel : class
            => TryUpdateModelAsync(model, string.Empty);

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix)
            where TModel : class
        {
            if (_posted is TModel)
            {
                foreach (var property in typeof(TModel).GetProperties().Where(property => property.CanRead && property.CanWrite))
                {
                    property.SetValue(model, property.GetValue(_posted));
                }
            }

            return Task.FromResult(true);
        }

        public Task<bool> TryUpdateModelAsync<TModel>(TModel model, string prefix, params System.Linq.Expressions.Expression<Func<TModel, object>>[] includeExpressions)
            where TModel : class
            => TryUpdateModelAsync(model, prefix);

        public bool TryValidateModel(object model)
            => true;

        public bool TryValidateModel(object model, string prefix)
            => true;
    }
}
