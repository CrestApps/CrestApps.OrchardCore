using System.Text.Json;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;

namespace CrestApps.OrchardCore.Tests.Core.Schemas;

public sealed class SettingsRecipeStepTests
{
    [Fact]
    public async Task Name_ReturnsSettings()
    {
        var step = new SettingsRecipeStep([]);

        Assert.Equal("Settings", step.Name);
    }

    [Fact]
    public async Task GetSchemaAsync_ReturnsValidSchema()
    {
        var step = new SettingsRecipeStep([]);
        var schema = await step.GetSchemaAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(schema);

        var json = JsonSerializer.Serialize(schema);

        Assert.Contains("\"enum\":[\"Settings\",\"settings\"]", json);
        Assert.Contains("\"HomeRoute\"", json);
        Assert.Contains("\"CacheMode\"", json);
    }

    [Fact]
    public async Task GetSchemaAsync_ReturnsCachedInstance()
    {
        var step = new SettingsRecipeStep([]);
        var first = await step.GetSchemaAsync(TestContext.Current.CancellationToken);
        var second = await step.GetSchemaAsync(TestContext.Current.CancellationToken);

        Assert.Same(first, second);
    }

    [Fact]
    public async Task GetSchemaAsync_IncludesRegisteredSiteSettingsDefinitions()
    {
        var step = new SettingsRecipeStep(
        [
            new AdminSettingsSchema(),
            new GeneralAISettingsSchema(),
        ]);

        var json = JsonSerializer.Serialize(await step.GetSchemaAsync(TestContext.Current.CancellationToken));

        Assert.Contains("\"AdminSettings\"", json);
        Assert.Contains("\"DisplayThemeToggler\"", json);
        Assert.Contains("\"GeneralAISettings\"", json);
    }
}
