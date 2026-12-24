using System.Security.Claims;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Recipes;
using CrestApps.OrchardCore.AI.Agent.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Services;
using CrestApps.OrchardCore.Tests.AI.Access;
using Json.Schema;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.FileProviders;
using Moq;
using OrchardCore.Deployment;
using OrchardCore.Environment.Shell;
using OrchardCore.FileStorage;
using OrchardCore.Json;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;

namespace CrestApps.OrchardCore.Tests.Agent.Recipes;

/// <summary>
/// SEC-A3: the recipe tools run for whoever drives the chat. A tool gated by a narrower permission than the general import
/// may import only its own steps, and the tool that runs a named recipe is refused to a visitor.
/// </summary>
public sealed class RecipeToolScopeTests
{
    [Fact]
    public async Task ContentTypeTool_RefusesARecipeWithARolesStep()
    {
        var services = CreateRecipeServices();
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["recipe"] = """{"steps":[{"name":"ContentDefinition","ContentTypes":[]},{"name":"Roles","Roles":[]}]}""",
        })
        {
            Services = services,
        };

        var result = await new CreateOrUpdateContentTypeDefinitionsTool().InvokeAsync(arguments, TestContext.Current.CancellationToken);

        var text = Assert.IsType<string>(result);
        Assert.StartsWith("This tool can only import", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ContentTypeTool_ImportsAContentDefinitionStep()
    {
        var services = CreateRecipeServices();
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["recipe"] = """{"steps":[{"name":"ContentDefinition","ContentTypes":[]}]}""",
        })
        {
            Services = services,
        };

        var result = await new CreateOrUpdateContentTypeDefinitionsTool().InvokeAsync(arguments, TestContext.Current.CancellationToken);

        Assert.Equal("Recipe was successfully imported", Assert.IsType<string>(result));
    }

    /// <summary>
    /// Orchard's recipe executor evaluates a <c>[js: ...]</c> (or <c>[file: ...]</c>) directive in every string of a step
    /// before the step's handler runs, and the scripts can read the shell configuration and create, change or delete
    /// content. A step the tool may run must not carry one, or EditContentTypes would read the SMTP password into a display
    /// name.
    /// </summary>
    [Theory]
    [InlineData("""{"steps":[{"name":"ContentDefinition","ContentTypes":[{"Name":"Leak","DisplayName":"[js: configuration('OrchardCore_Email_Smtp:Password','')]"}]}]}""")]
    [InlineData("""{"variables":{"secret":"[js: configuration('OrchardCore_Email_Smtp:Password')]"},"steps":[{"name":"ContentDefinition","ContentTypes":[{"Name":"Leak","DisplayName":"[js:variables('secret')]"}]}]}""")]
    [InlineData("""{"steps":[{"name":"ContentDefinition","ContentTypes":[{"Name":"Leak","Settings":{"Notes":["[file:text('../appsettings.json')]"]}}]}]}""")]
    public async Task ContentTypeTool_RefusesAScriptDirectiveInAnAllowedStep(string recipe)
    {
        var handler = new Mock<IDeploymentTargetHandler>();
        var services = CreateRecipeServices(handler.Object);
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["recipe"] = recipe,
        })
        {
            Services = services,
        };

        var result = await new CreateOrUpdateContentTypeDefinitionsTool().InvokeAsync(arguments, TestContext.Current.CancellationToken);

        var text = Assert.IsType<string>(result);
        Assert.StartsWith("This tool can't import a recipe with a script or file directive", text, StringComparison.Ordinal);
        handler.Verify(target => target.ImportFromFileAsync(It.IsAny<IFileProvider>()), Times.Never);
    }

    [Fact]
    public async Task ContentTypeTool_ImportsTextInBracketsThatIsNotADirective()
    {
        var handler = new Mock<IDeploymentTargetHandler>();
        var services = CreateRecipeServices(handler.Object);
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["recipe"] = """{"steps":[{"name":"ContentDefinition","ContentTypes":[{"Name":"Note","DisplayName":"[Draft] notes","Description":"[10 to 12]"}]}]}""",
        })
        {
            Services = services,
        };

        var result = await new CreateOrUpdateContentTypeDefinitionsTool().InvokeAsync(arguments, TestContext.Current.CancellationToken);

        Assert.Equal("Recipe was successfully imported", Assert.IsType<string>(result));
        handler.Verify(target => target.ImportFromFileAsync(It.IsAny<IFileProvider>()), Times.Once);
    }

    [Fact]
    public async Task WorkflowTool_RefusesARecipeWithASettingsStep()
    {
        var services = CreateRecipeServices();
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["recipe"] = """{"steps":[{"name":"WorkflowType","data":[]},{"name":"Settings"}]}""",
        })
        {
            Services = services,
        };

        var result = await new CreateOrUpdateWorkflowTool().InvokeAsync(arguments, TestContext.Current.CancellationToken);

        var text = Assert.IsType<string>(result);
        Assert.StartsWith("This tool can only import", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteNonStartupRecipe_IsRefusedToAnAnonymousCaller()
    {
        using var services = new ServiceCollection()
            .AddAuthorizedCaller()
            .AddCaller(new ClaimsPrincipal(new ClaimsIdentity()))
            .BuildServiceProvider();

        var decision = await AIToolAccessTestServices.DecideAsync(ExecuteStartupRecipesTool.TheName, services, new() { ["recipeName"] = "blog" });

        Assert.False(decision.IsAllowed);
    }

    /// <summary>
    /// Round 5: the workflow editor gives an AI completion task only the tools its user may use, but this tool needs
    /// ManageWorkflows, not ManageRecipes, and imported the task's tools unchecked.
    /// </summary>
    [Theory]
    [InlineData("secret", false)]
    [InlineData("allowed", true)]
    public async Task WorkflowTool_ImportsAnAICompletionTaskOnlyWithToolsTheCallerMayUse(string toolName, bool imported)
    {
        // Arrange
        var evaluator = new Mock<CrestApps.Core.AI.Tooling.IAIToolAccessEvaluator>();
        evaluator.Setup(e => e.IsAuthorizedAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), It.IsAny<string>()))
            .ReturnsAsync((System.Security.Claims.ClaimsPrincipal _, string tool) => tool == "allowed");
        var services = CreatePolicyServices(evaluator.Object);
        var recipe = $$$$"""
            {"steps":[{"name":"WorkflowType","data":[{"WorkflowTypeId":"w1","Name":"Summarize","Activities":[
              {"ActivityId":"a1","Name":"AICompletionWithConfigTask","Properties":{"PromptTemplate":"Hi","ResultPropertyName":"r","Interaction":{"toolNames":["{{{{toolName}}}}"]}}}
            ]}]}]}
            """;

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(CreateOrUpdateWorkflowTool.TheName, services, new() { ["recipe"] = recipe });

        // Assert
        Assert.Equal(imported, decision.IsAllowed);

        if (!imported)
        {
            Assert.Contains("secret", decision.Reason, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Round 8: the workflow editor offers an AI completion task only the tool instances its user may use (by the
    /// instance's function), and this tool imported the task's ToolInstanceNames unchecked. A name that is no instance
    /// the caller may use, a missing one included, is refused.
    /// </summary>
    [Theory]
    [InlineData("secret-instance", false)]
    [InlineData("missing-instance", false)]
    [InlineData("Allowed-Instance", true)]
    public async Task WorkflowTool_ImportsAnAICompletionTaskOnlyWithToolInstancesTheCallerMayUse(string instanceName, bool imported)
    {
        // Arrange: the caller may use the "allowed-instance" instance only.
        var evaluator = new Mock<CrestApps.Core.AI.Tooling.IAIToolAccessEvaluator>();
        var instances = new Mock<CrestApps.OrchardCore.AI.Core.Services.IAIToolInstanceAccessor>();
        instances.Setup(accessor => accessor.GetAccessibleInstancesAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new CrestApps.Core.AI.Tooling.AIToolInstance { Name = "allowed-instance" }]);
        var services = CreatePolicyServices(evaluator.Object, instances.Object);
        var recipe = $$$$$$"""
            {"steps":[{"name":"WorkflowType","data":[{"WorkflowTypeId":"w1","Name":"Summarize","Activities":[
              {"ActivityId":"a1","Name":"AICompletionWithConfigTask","Properties":{"PromptTemplate":"Hi","ResultPropertyName":"r","Interaction":{"properties":{"aiToolInstanceMetadata":{"toolInstanceNames":["{{{{{{instanceName}}}}}}"]}}}}}
            ]}]}]}
            """;

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(CreateOrUpdateWorkflowTool.TheName, services, new() { ["recipe"] = recipe });

        // Assert
        Assert.Equal(imported, decision.IsAllowed);

        if (!imported)
        {
            Assert.Contains(instanceName, decision.Reason, StringComparison.Ordinal);
        }
    }

    private static ServiceProvider CreatePolicyServices(CrestApps.Core.AI.Tooling.IAIToolAccessEvaluator evaluator, CrestApps.OrchardCore.AI.Core.Services.IAIToolInstanceAccessor instanceAccessor = null)
    {
        var services = new ServiceCollection()
            .AddSingleton(evaluator)
            .AddAuthorizedCaller();

        if (instanceAccessor is not null)
        {
            services.AddSingleton(instanceAccessor);
        }

        return services.BuildServiceProvider();
    }

    private static ServiceProvider CreateRecipeServices(params IDeploymentTargetHandler[] targetHandlers)
    {
        IRecipeStep[] steps = [CreateStep("ContentDefinition"), CreateStep("Roles"), CreateStep("WorkflowType"), CreateStep("Settings")];
        var tempDirectoryProvider = new Mock<ITempDirectoryProvider>();
        tempDirectoryProvider
            .Setup(provider => provider.GetTempFileName(It.IsAny<string>()))
            .Returns((string extension) => Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + (extension ?? string.Empty)));

        return new ServiceCollection()
            .AddSingleton(new RecipeSchemaService(steps))
            .AddSingleton(new RecipeExecutionService(targetHandlers, Options.Create(new DocumentJsonSerializerOptions()), tempDirectoryProvider.Object, NullLogger<RecipeExecutionService>.Instance))
            .AddSingleton<ILogger<CreateOrUpdateContentTypeDefinitionsTool>>(NullLogger<CreateOrUpdateContentTypeDefinitionsTool>.Instance)
            .AddSingleton<ILogger<CreateOrUpdateWorkflowTool>>(NullLogger<CreateOrUpdateWorkflowTool>.Instance)
            .AddAuthorizedCaller()
            .BuildServiceProvider();
    }

    private static IRecipeStep CreateStep(string name)
    {
        var step = new Mock<IRecipeStep>();
        step.SetupGet(x => x.Name).Returns(name);
        step.Setup(x => x.GetSchemaAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
            new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const(name)))
                .Required("name")
                .AdditionalProperties(true)
                .Build());

        return step.Object;
    }
}
