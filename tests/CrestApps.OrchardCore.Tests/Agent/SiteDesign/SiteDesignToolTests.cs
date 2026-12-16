using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.SiteDesign;
using CrestApps.OrchardCore.AI.Agent.Widgets;
using CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Deployment;
using OrchardCore.Deployment.Services;
using OrchardCore.DisplayManagement.Extensions;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Environment.Shell;
using OrchardCore.Recipes.Models;
using OrchardCore.Recipes.Services;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Agent.SiteDesign;

/// <summary>
/// <c>setTheme</c> sets a theme only for what it is made for, the site or the admin, as the Themes page does;
/// <c>listLayers</c> says when the site has more widgets than it lists.
/// </summary>
public sealed class SiteDesignToolTests
{
    [Theory]
    [InlineData("TheOldAdmin", null, "Admin", "admin")]
    [InlineData("TheOldAdmin", "admin", "Admin", "admin")]
    [InlineData("TheBlogTheme", null, "Site", "site")]
    public async Task SetTheme_SetsTheThemeForWhatItIsMadeFor(string themeId, string kind, string property, string answered)
    {
        // Arrange
        var recipes = new RecordingRecipeStep();
        await using var services = CreateThemeServices(recipes);

        // Act
        var answer = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SetThemeTool(), services, Arguments(themeId, kind)));

        // Assert
        var step = Assert.Single(recipes.Steps);

        Assert.Equal(themeId, step[property]?.GetValue<string>());
        Assert.False(step.ContainsKey(property == "Admin" ? "Site" : "Admin"));
        Assert.Equal(answered, answer.GetProperty("kind").GetString());
    }

    [Theory]
    [InlineData("TheOldAdmin", "site", "Nothing was changed: 'TheOldAdmin' is an admin theme, so it can't be the site theme. Use listThemes to find one.")]
    [InlineData("TheBlogTheme", "admin", "Nothing was changed: 'TheBlogTheme' is a site theme, so it can't be the admin theme. Use listThemes to find one.")]
    public async Task SetTheme_RefusesAThemeMadeForTheOther(string themeId, string kind, string expected)
    {
        // Arrange
        var recipes = new RecordingRecipeStep();
        await using var services = CreateThemeServices(recipes);

        // Act
        var answer = await AgentToolTestContext.InvokeAsync(new SetThemeTool(), services, Arguments(themeId, kind));

        // Assert
        Assert.Equal(expected, answer);
        Assert.Empty(recipes.Steps);
    }

    [Theory]
    [InlineData(200, false)]
    [InlineData(201, true)]
    public async Task ListLayers_SaysWhenWidgetsAreLeftOut(int count, bool truncated)
    {
        // Arrange
        var path = LeadTestStore.DatabasePath("layers");

        try
        {
            using var store = await LeadTestStore.CreateAsync($"Data Source={path};Pooling=False");

            await using (var session = store.CreateSession())
            {
                for (var index = 0; index < count; index++)
                {
                    var widget = new ContentItem { ContentItemId = $"widget-{index}", ContentItemVersionId = $"version-{index}", ContentType = "Html", Latest = true, Published = true };

                    widget.Content["LayerMetadata"] = new JsonObject { ["Layer"] = "Always", ["Zone"] = "Content", ["Position"] = 1d };
                    await session.SaveAsync(widget, cancellationToken: TestContext.Current.CancellationToken);
                }

                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await using var reader = store.CreateSession();
            var definitions = new Mock<IContentDefinitionManager>();
            definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync([new ContentTypeDefinitionBuilder().WithName("Html").Stereotype("Widget").Build()]);

            var services = AgentToolTestContext.CreateServices();
            services.AddSingleton(definitions.Object);
            services.AddSingleton(reader);
            AddDeploymentStep(services, "AllLayersDeploymentStep", new JsonObject { ["name"] = "Layers", ["Layers"] = new JsonArray(new JsonObject { ["Name"] = "Always" }) });

            // Act
            var answer = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new ListLayersTool(), services.BuildServiceProvider()));

            // Assert
            Assert.Equal(200, answer.GetProperty("widgets").GetArrayLength());
            Assert.Equal(truncated, answer.TryGetProperty("truncated", out _));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static Dictionary<string, object> Arguments(string themeId, string kind)
    {
        var arguments = new Dictionary<string, object> { ["themeId"] = themeId };

        if (kind is not null)
        {
            arguments["kind"] = kind;
        }

        return arguments;
    }

    private static ServiceProvider CreateThemeServices(RecordingRecipeStep recipes)
    {
        var themes = new[] { CreateTheme("TheOldAdmin", "Bootstrap", "Admin"), CreateTheme("TheBlogTheme", "Bootstrap", "Blog") };
        var extensions = new Mock<IExtensionManager>();
        extensions.Setup(manager => manager.GetExtensions()).Returns(themes);

        var features = new Mock<IShellFeaturesManager>();
        features.Setup(manager => manager.GetEnabledFeaturesAsync()).ReturnsAsync(themes.Select(theme => Mock.Of<IFeatureInfo>(feature => feature.Id == theme.Id && feature.Extension == theme)).ToArray());

        var services = AgentToolTestContext.CreateServices();
        services.AddSingleton(extensions.Object);
        services.AddSingleton(features.Object);
        services.AddSingleton<IRecipeStepHandler>(recipes);
        AddDeploymentStep(services, "ThemesDeploymentStep", new JsonObject { ["name"] = "Themes", ["Site"] = "TheTheme", ["Admin"] = "TheAdmin" });

        return services.BuildServiceProvider();
    }

    private static IThemeExtensionInfo CreateTheme(string id, params string[] tags)
    {
        var manifest = new Mock<IManifestInfo>();
        manifest.SetupGet(info => info.Name).Returns(id);
        manifest.SetupGet(info => info.Tags).Returns(tags);

        return Mock.Of<IThemeExtensionInfo>(theme => theme.Id == id && theme.Manifest == manifest.Object);
    }

    private static void AddDeploymentStep(IServiceCollection services, string name, JsonObject recipeStep)
    {
        var factory = new Mock<IDeploymentStepFactory>();
        factory.SetupGet(step => step.Name).Returns(name);
        factory.Setup(step => step.Create()).Returns(new EmptyStep());

        var deploymentManager = new Mock<IDeploymentManager>();
        deploymentManager
            .Setup(manager => manager.ExecuteDeploymentPlanAsync(It.IsAny<DeploymentPlan>(), It.IsAny<DeploymentPlanResult>()))
            .Callback((DeploymentPlan _, DeploymentPlanResult result) => result.Steps.Add(recipeStep))
            .Returns(Task.CompletedTask);

        services.AddSingleton(factory.Object);
        services.AddSingleton(deploymentManager.Object);
    }

    private sealed class RecordingRecipeStep : IRecipeStepHandler
    {
        public List<JsonObject> Steps { get; } = [];

        public Task ExecuteAsync(RecipeExecutionContext context)
        {
            Steps.Add(context.Step);

            return Task.CompletedTask;
        }
    }

    private sealed class EmptyStep : DeploymentStep
    {
    }
}
