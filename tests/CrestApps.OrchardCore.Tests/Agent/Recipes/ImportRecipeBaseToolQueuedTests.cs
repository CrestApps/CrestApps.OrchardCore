using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Services;
using Json.Schema;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.FileStorage;
using OrchardCore.Json;

namespace CrestApps.OrchardCore.Tests.Agent.Recipes;

/// <summary>
/// A recipe a tool imports during a request only runs after it, so the tool must not say that it was imported, and it
/// refuses what it can tell is wrong before it queues it.
/// </summary>
public sealed class ImportRecipeBaseToolQueuedTests
{
    [Fact]
    public async Task ARecipeThatRunsAfterTheRequest_IsReportedAsQueued_NotAsImported()
    {
        // Act
        var text = await InvokeInScopeAsync("""{"steps":[{"name":"feature","enable":["OrchardCore.Title"]}]}""");

        // Assert
        Assert.Contains("queued, not imported yet", text, StringComparison.Ordinal);
        Assert.Contains("log", text, StringComparison.Ordinal);
        Assert.DoesNotContain("successfully", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("No enabled feature", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStepNoEnabledFeatureDescribes_IsNamedInTheAnswer()
    {
        // Act
        var text = await InvokeInScopeAsync("""{"steps":[{"name":"FEATURE"},{"name":"featrue"}]}""");

        // Assert
        Assert.Contains("queued, not imported yet", text, StringComparison.Ordinal);
        Assert.Contains("skipped without an error: 'featrue'.", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"steps":[{"name":"feature"}""")]
    [InlineData("not a recipe")]
    public async Task MalformedJson_IsRefused_BeforeAnythingIsQueued(string recipe)
    {
        // Act
        var text = await InvokeInScopeAsync(recipe);

        // Assert
        Assert.Contains("not valid JSON", text, StringComparison.Ordinal);
        Assert.DoesNotContain("queued", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"steps":[]}""")]
    [InlineData("""{"name":"Empty"}""")]
    [InlineData("""{"steps":[{"enable":["OrchardCore.Title"]}]}""")]
    [InlineData("""{"steps":[],"steps":[]}""")]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task ARecipeWithoutANamedStep_IsRefused_BeforeAnythingIsQueued(string recipe)
    {
        // Act
        var text = await InvokeInScopeAsync(recipe);

        // Assert
        Assert.StartsWith("Invalid recipe format.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("queued", text, StringComparison.Ordinal);
    }

    private static async Task<string> InvokeInScopeAsync(string recipe)
    {
        object result = null;

        // A service scope never runs its deferred work, so the test sees only what the tool answers.
        var shellContext = new ShellContext
        {
            Settings = new ShellSettings { Name = "Default" },
            ServiceProvider = CreateServices(),
            IsActivated = true,
        };

        await new ShellScope(shellContext).UsingServiceScopeAsync(async scope =>
        {
            var arguments = new AIFunctionArguments(new Dictionary<string, object> { ["recipe"] = recipe })
            {
                Services = scope.ServiceProvider,
            };

            result = await new TestImportRecipeTool().InvokeAsync(arguments, TestContext.Current.CancellationToken);
        });

        return Assert.IsType<string>(result);
    }

    private static ServiceProvider CreateServices()
    {
        var step = new Mock<IRecipeStep>();
        step.SetupGet(x => x.Name).Returns("feature");
        step.Setup(x => x.GetSchemaAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .Properties(("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const("feature")))
            .Required("name")
            .AdditionalProperties(true)
            .Build());

        return new ServiceCollection()
            .AddSingleton(new RecipeSchemaService([step.Object]))
            .AddSingleton(new RecipeExecutionService(
                [],
                Options.Create(new DocumentJsonSerializerOptions()),
                Mock.Of<ITempDirectoryProvider>(),
                NullLogger<RecipeExecutionService>.Instance))
            .AddSingleton<ILogger<ImportRecipeBaseTool>>(NullLogger<ImportRecipeBaseTool>.Instance)
            .BuildServiceProvider();
    }

    private sealed class TestImportRecipeTool : ImportRecipeBaseTool
    {
        public override string Name => "testImportRecipe";

        public override string Description => "Test import recipe tool.";
    }
}
