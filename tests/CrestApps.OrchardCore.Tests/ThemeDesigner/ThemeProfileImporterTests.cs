using System.Text.Json.Nodes;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Deployments;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Recipes;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Deployment;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// Profiles travel between sites by recipe and deployment plan. A recipe runs without a user, and what it brings is still
/// checked like what a designer saves.
/// </summary>
public sealed class ThemeProfileImporterTests : IAsyncLifetime
{
    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Fact]
    public async Task Recipe_WithoutAUser_CreatesAndPublishesTheProfileOnce()
    {
        // Arrange
        _harness.SignOut();
        var recipe = CreateRecipe("Holiday", publish: true, CreateTemplate("Menu", "<nav></nav>"));

        // Act
        var first = await RunAsync(recipe);
        var versionId = (await _harness.Store.GetPublishedAsync()).VersionId;
        var second = await RunAsync(recipe);

        // Assert
        Assert.Empty(first.Errors);
        Assert.Empty(second.Errors);
        Assert.Equal("Holiday", (await _harness.Store.GetPublishedAsync()).ProfileName);
        Assert.Equal("<nav></nav>", await _harness.GetPublishedTemplateAsync("Menu"));
        Assert.Equal(versionId, (await _harness.Store.GetPublishedAsync()).VersionId);
        Assert.Equal(2, (await _harness.Store.ListAsync()).Count);
    }

    [Fact]
    public async Task Recipe_ForAProfileByName_ReplacesItsItemsAndPublishesNothing()
    {
        // Arrange
        var menuId = (await _harness.SaveTemplateAsync("Menu", "<ul></ul>")).Id;
        await _harness.SaveTemplateAsync("Footer", "<footer></footer>");

        // Act
        var context = await RunAsync(CreateRecipe("standard", publish: false, CreateTemplate("Menu", "<nav></nav>")));

        // Assert
        Assert.Empty(context.Errors);
        var item = Assert.Single((await _harness.GetContentAsync()).Items);
        Assert.Equal((menuId, "<nav></nav>"), (item.ItemId, item.Content));
        Assert.Null((await _harness.Store.GetPublishedAsync()).ProfileId);
    }

    [Fact]
    public async Task Recipe_WithATemplateThatWouldBreakTheSite_ImportsNothingOfTheProfile()
    {
        // Act
        var context = await RunAsync(CreateRecipe("Holiday", publish: true, CreateTemplate("Menu", "<nav></nav>"), CreateTemplate("Layout", "<html></html>")));

        // Assert
        Assert.Contains("The profile 'Holiday' isn't imported", Assert.Single(context.Errors));
        Assert.Equal("Standard", Assert.Single(await _harness.Store.ListAsync()).Name);
    }

    [Fact]
    public async Task Recipe_WithTheSameItemTwice_IsRefused()
    {
        // Arrange
        var item = CreateTemplate("Menu", "<nav></nav>");
        item["ItemId"] = "item-1";
        var copy = item.DeepClone().AsObject();
        copy["Name"] = "Footer";

        // Act
        var context = await RunAsync(CreateRecipe("Holiday", publish: false, item, copy));

        // Assert
        Assert.Contains("the same item twice", Assert.Single(context.Errors));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeploymentPlan_ReplayedOnAnotherSite_BringsEveryItem(bool publish)
    {
        // Arrange
        await _harness.SaveResourceAsync(new SiteResource { Name = "look", Content = "body { color: red; }", Position = 3 });
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");
        await _harness.AddLayerAsync();
        await _harness.SaveAsync(_harness.CreateWidget("Banner"));
        Assert.Empty((await _harness.PublishAsync()).Errors);

        var plan = new DeploymentPlanResult(null, new RecipeDescriptor());
        var source = new AppearanceProfilesDeploymentSource(_harness.Store);

        // Act
        await source.ProcessDeploymentStepAsync(new AppearanceProfilesDeploymentStep { PublishOnImport = publish }, plan);

        await using var other = await ThemeDesignHarness.CreateAsync();
        other.SignOut();
        var context = await RunAsync(Assert.Single(plan.Steps), other);

        // Assert: the other site had an empty profile by the same name.
        Assert.Empty(context.Errors);
        Assert.DoesNotContain("ServedContent", plan.Steps.Single().ToJsonString());
        Assert.DoesNotContain(ThemeDesignHarness.UserId, plan.Steps.Single().ToJsonString());

        var expected = await _harness.GetContentAsync();
        var actual = await other.GetContentAsync();
        Assert.Equal(expected.Items.Select(item => item.GetFingerprint()), actual.Items.Select(item => item.GetFingerprint()));
        Assert.Equal(publish, (await other.Store.GetPublishedAsync()).ProfileId is not null);
    }

    private static JsonObject CreateTemplate(string name, string content)
        => new()
        {
            [nameof(ThemeProfileItem.Kind)] = ThemeProfileItemKinds.SiteTemplate,
            [nameof(ThemeProfileItem.Name)] = name,
            [nameof(ThemeProfileItem.Content)] = content,
        };

    private static JsonObject CreateRecipe(string name, bool publish, params JsonObject[] items)
        => new()
        {
            ["name"] = ThemeDesignerConstants.RecipeStepName,
            ["Profiles"] = new JsonArray(new JsonObject
            {
                ["Name"] = name,
                ["Publish"] = publish,
                ["Items"] = new JsonArray([.. items]),
            }),
        };

    private async Task<RecipeExecutionContext> RunAsync(JsonObject step, ThemeDesignHarness harness = null)
    {
        harness ??= _harness;

        var context = new RecipeExecutionContext { Name = ThemeDesignerConstants.RecipeStepName, Step = step };

        await new AppearanceProfilesStep(harness.Importer).ExecuteAsync(context);
        await harness.CommitAsync();

        return context;
    }
}
