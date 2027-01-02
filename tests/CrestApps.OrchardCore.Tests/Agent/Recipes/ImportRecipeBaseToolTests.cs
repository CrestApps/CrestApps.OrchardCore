using System.Text.Json;
using System.Text.Json.Nodes;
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
using OrchardCore.FileStorage;
using OrchardCore.Json;

namespace CrestApps.OrchardCore.Tests.Agent.Recipes;

public sealed class ImportRecipeBaseToolTests
{
    [Fact]
    public async Task InvokeAsync_WithSchemaInvalidRecipe_ShouldReturnSharedSchemaValidationMessage()
    {
        // Arrange
        var featureStep = CreateRecipeStep(
            "feature",
            new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(
                    ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const("feature")),
                    ("enable", new JsonSchemaBuilder().Type(SchemaValueType.Array)))
                .Required("name")
                .AdditionalProperties(true)
                .Build());
        var contentStep = CreateRecipeStep(
            "content",
            new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(
                    ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const("content")),
                    ("data", new JsonSchemaBuilder().Type(SchemaValueType.Array)))
                .Required("name")
                .AdditionalProperties(true)
                .Build());
        var services = CreateServices([featureStep.Object, contentStep.Object]);
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["recipe"] = """{"steps":[{"name":"feature","enable":"not-an-array"}]}""",
        })
        {
            Services = services,
        };
        var tool = new TestImportRecipeTool();

        // Act
        var result = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        // Assert
        var text = Assert.IsType<string>(result);
        Assert.Contains("Invalid recipe format.", text, StringComparison.Ordinal);
        Assert.Contains("\"steps\"", text, StringComparison.Ordinal);
        Assert.Contains("\"examples\":[\"content\",\"feature\"]", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvokeAsync_WithValidRecipe_ShouldReturnSuccessMessage()
    {
        // Arrange
        var featureStep = CreateRecipeStep(
            "feature",
            new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(
                    ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const("feature")),
                    ("enable", new JsonSchemaBuilder().Type(SchemaValueType.Array)))
                .Required("name")
                .AdditionalProperties(true)
                .Build());
        var services = CreateServices([featureStep.Object]);
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["recipe"] = """{"steps":[{"name":"feature","enable":["OrchardCore.Title"]}]}""",
        })
        {
            Services = services,
        };
        var tool = new TestImportRecipeTool();

        // Act
        var result = await tool.InvokeAsync(arguments, TestContext.Current.CancellationToken);

        // Assert
        var text = Assert.IsType<string>(result);
        Assert.Equal("Recipe was successfully imported", text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvokeAsync_WithTheRecipeAsAnObject_ReadsItLikeText(bool isElement)
    {
        // Arrange
        const string recipe = """{"steps":[{"name":"feature","enable":["OrchardCore.Title"]}]}""";
        var featureStep = CreateRecipeStep(
            "feature",
            new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const("feature")))
                .Required("name")
                .AdditionalProperties(true)
                .Build());
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["recipe"] = isElement ? JsonElement.Parse(recipe) : JsonNode.Parse(recipe),
        })
        {
            Services = CreateServices([featureStep.Object]),
        };

        // Act
        var result = await new TestImportRecipeTool().InvokeAsync(arguments, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Recipe was successfully imported", result);
    }

    [Fact]
    public async Task InvokeAsync_WithSchemaInvalidRecipe_SaysWhatIsWrongBeforeTheSchema()
    {
        // Arrange
        var featureStep = CreateRecipeStep(
            "feature",
            new JsonSchemaBuilder()
                .Type(SchemaValueType.Object)
                .Properties(
                    ("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const("feature")),
                    ("enable", new JsonSchemaBuilder().Type(SchemaValueType.Array)))
                .Required("name")
                .AdditionalProperties(true)
                .Build());
        var arguments = new AIFunctionArguments(new Dictionary<string, object>
        {
            ["recipe"] = """{"steps":[{"name":"feature","enable":"not-an-array"}]}""",
        })
        {
            Services = CreateServices([
                featureStep.Object,
                .. Enumerable.Range(1, 12).Select(i => CreateRecipeStep(
                    $"other{i}",
                    new JsonSchemaBuilder()
                        .Type(SchemaValueType.Object)
                        .Properties(("name", new JsonSchemaBuilder().Type(SchemaValueType.String).Const($"other{i}")))
                        .Required("name")
                        .Build()).Object),
            ]),
        };

        // Act
        var text = Assert.IsType<string>(await new TestImportRecipeTool().InvokeAsync(arguments, TestContext.Current.CancellationToken));

        // Assert
        var reason = text[text.IndexOf("What is wrong:", StringComparison.Ordinal)..text.IndexOf("The recipe must match", StringComparison.Ordinal)];

        Assert.StartsWith("- /steps/0/enable:", Assert.Single(reason.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(1)), StringComparison.Ordinal);
    }

    private static ServiceProvider CreateServices(IEnumerable<IRecipeStep> recipeSteps)
    {
        var recipeSchemaService = new RecipeSchemaService(recipeSteps);
        var tempDirectoryProvider = new Mock<ITempDirectoryProvider>();
        tempDirectoryProvider
            .Setup(provider => provider.GetTempFileName(It.IsAny<string>()))
            .Returns((string extension) => Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + (extension ?? string.Empty)));

        var recipeExecutionService = new RecipeExecutionService(
            [],
            Options.Create(new DocumentJsonSerializerOptions()),
            tempDirectoryProvider.Object,
            NullLogger<RecipeExecutionService>.Instance);

        return new ServiceCollection()
            .AddSingleton(recipeSchemaService)
            .AddSingleton(recipeExecutionService)
            .AddSingleton<ILogger<ImportRecipeBaseTool>>(NullLogger<ImportRecipeBaseTool>.Instance)
            .AddAuthorizedCaller()
            .BuildServiceProvider();
    }

    private static Mock<IRecipeStep> CreateRecipeStep(string name, JsonSchema schema)
    {
        var step = new Mock<IRecipeStep>();
        step.SetupGet(x => x.Name).Returns(name);
        step.Setup(x => x.GetSchemaAsync(It.IsAny<CancellationToken>())).ReturnsAsync(schema);

        return step;
    }

    private sealed class TestImportRecipeTool : ImportRecipeBaseTool
    {
        public override string Name => "testImportRecipe";

        public override string Description => "Test import recipe tool.";
    }
}
