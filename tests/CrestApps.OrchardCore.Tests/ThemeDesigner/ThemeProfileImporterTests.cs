using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Deployments;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Recipes;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.Logging.Abstractions;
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
        var versionId = (await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).VersionId;
        var second = await RunAsync(recipe);

        // Assert
        Assert.Empty(first.Errors);
        Assert.Empty(second.Errors);
        Assert.Equal("Holiday", (await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).ProfileName);
        Assert.Equal("<nav></nav>", await _harness.GetPublishedTemplateAsync("Menu"));
        Assert.Equal(versionId, (await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).VersionId);
        Assert.Equal(2, (await _harness.Store.ListAsync(TestContext.Current.CancellationToken)).Count);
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
        Assert.Null((await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).ProfileId);
    }

    [Fact]
    public async Task Recipe_WithATemplateThatWouldBreakTheSite_ImportsNothingOfTheProfile()
    {
        // Act
        var context = await RunAsync(CreateRecipe("Holiday", publish: true, CreateTemplate("Menu", "<nav></nav>"), CreateTemplate("Layout", "<html></html>")));

        // Assert
        Assert.Contains("The profile 'Holiday' isn't imported", Assert.Single(context.Errors));
        Assert.Equal("Standard", Assert.Single(await _harness.Store.ListAsync(TestContext.Current.CancellationToken)).Name);
    }

    [Fact]
    public async Task Recipe_WithTheSameItemTwice_IsRefused()
    {
        // Arrange
        var item = CreateTemplate("Menu", "<nav></nav>");
        item["ItemId"] = UniqueId.GenerateId();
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
        await _harness.AddLayerAsync("Unused");
        await _harness.SaveAsync(_harness.CreateWidget("Banner"));
        Assert.Empty((await _harness.PublishAsync()).Errors);

        var plan = new DeploymentPlanResult(null, new RecipeDescriptor());
        var source = new AppearanceProfilesDeploymentSource(_harness.Store, [_harness.Layers]);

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
        Assert.Equal(publish, (await other.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).ProfileId is not null);

        // The layer of the widget came along, so it shows there too.
        Assert.Equal([ThemeDesignHarness.LayerName], await other.Layers.GetNamesAsync());
        Assert.Equal("*", Assert.IsType<ThemeDesignHarness.PageCondition>(Assert.Single((await other.Layers.GetRulesAsync())[ThemeDesignHarness.LayerName].Conditions)).Path);
    }

    [Fact]
    public async Task Recipe_WithALayerTheSiteHas_LeavesItAsItIs()
    {
        // Arrange
        await _harness.AddLayerAsync(ThemeDesignHarness.LayerName, new ThemeDesignHarness.PageCondition { Path = "/here" });
        var recipe = CreateRecipe("Holiday", publish: false);
        recipe["Layers"] = new JsonArray(
            CreateLayer("every page", typeof(ThemeDesignHarness.PageCondition), "/there"),
            CreateLayer("Home page", typeof(ThemeDesignHarness.PageCondition), "/"),
            CreateLayer("Unknown", null, "/"));

        // Act
        var context = await RunAsync(recipe);

        // Assert
        var rules = await _harness.Layers.GetRulesAsync();

        Assert.Contains("The layer 'Unknown' isn't added", Assert.Single(context.Errors));
        Assert.Equal(["Every page", "Home page"], rules.Keys.Order());
        Assert.Equal("/here", Assert.IsType<ThemeDesignHarness.PageCondition>(Assert.Single(rules["Every page"].Conditions)).Path);
        Assert.All(rules.Values, rule => Assert.False(string.IsNullOrEmpty(Assert.Single(rule.Conditions).ConditionId)));
        Assert.Contains(await _harness.Store.ListAsync(TestContext.Current.CancellationToken), profile => profile.Name == "Holiday");
    }

    /// <summary>
    /// The layers can also come in Orchard Core's own step, before or after the profiles.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Recipe_WithAWidgetWhoseLayerIsMissing_KeepsTheWidgetForWhenItIsThere(bool hasFeature)
    {
        // Arrange
        var widget = JsonSerializer.SerializeToNode(_harness.CreateWidget("Banner", layer: "Later")).AsObject();
        widget.Remove(nameof(ThemeProfileItem.ItemId));
        var recipe = CreateRecipe("Holiday", publish: true, widget);
        recipe["Layers"] = hasFeature ? null : new JsonArray(CreateLayer("Later", typeof(ThemeDesignHarness.PageCondition), "/"));
        _harness.HasLayers = hasFeature;
        _harness.SignInWith(ThemeDesignHarness.Everything);

        // Act
        var context = await RunAsync(recipe);

        // Assert
        Assert.Empty(context.Errors);
        Assert.Single((await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).Content.OfKind(ThemeProfileItemKinds.Widget));
        Assert.Empty(await _harness.Layers.GetNamesAsync());
    }

    [Fact]
    public async Task DeploymentPlan_WithUnpublishedChanges_ShowsVisitorsOfTheOtherSiteWhatTheySeeHere()
    {
        // Arrange
        await _harness.SaveTemplateAsync("Menu", "<ul>finished</ul>");
        Assert.Empty((await _harness.PublishAsync()).Errors);
        await _harness.SaveTemplateAsync("Menu", "<ul>half done</ul>");
        await _harness.SaveTemplateAsync("Footer", "<footer>half done</footer>");

        // Act
        var published = await ExportAndImportAsync(publish: true);
        var waiting = await ExportAndImportAsync(publish: false);

        // Assert
        Assert.Equal(("<ul>finished</ul>", null), published);
        Assert.Equal(("<ul>half done</ul>", "<footer>half done</footer>"), waiting);

        async Task<(string Menu, string Footer)> ExportAndImportAsync(bool publish)
        {
            var plan = new DeploymentPlanResult(null, new RecipeDescriptor());

            await new AppearanceProfilesDeploymentSource(_harness.Store, [_harness.Layers]).ProcessDeploymentStepAsync(new AppearanceProfilesDeploymentStep { PublishOnImport = publish }, plan);
            await using var other = await ThemeDesignHarness.CreateAsync();
            Assert.Empty((await RunAsync(Assert.Single(plan.Steps), other)).Errors);

            return publish
                ? (await other.GetPublishedTemplateAsync("Menu"), await other.GetPublishedTemplateAsync("Footer"))
                : ((await other.FindTemplateAsync("Menu"))?.Content, (await other.FindTemplateAsync("Footer"))?.Content);
        }
    }

    /// <summary>
    /// The addresses of the pages only take identifiers as Orchard Core and the CrestApps catalogs make them.
    /// </summary>
    [Theory]
    [InlineData("holiday", null)]
    [InlineData(null, "menu-template")]
    [InlineData(null, "a-much-longer-identifier-than-the-database-has-room-for")]
    public async Task Recipe_WithAnIdentifierNoPageCouldOpen_IsRefused(string profileId, string itemId)
    {
        // Arrange
        var item = CreateTemplate("Menu", "<nav></nav>");
        item["ItemId"] = itemId;
        var recipe = CreateRecipe("Holiday", publish: false, item);
        recipe["Profiles"][0]["ProfileId"] = profileId;

        // Act
        var context = await RunAsync(recipe);

        // Assert
        Assert.Contains($"'{profileId ?? itemId}' can't be an identifier", Assert.Single(context.Errors));
        Assert.Equal("Standard", Assert.Single(await _harness.Store.ListAsync(TestContext.Current.CancellationToken)).Name);
    }

    [Fact]
    public async Task Recipe_WithEmptyIdentifiers_GivesNewOnes()
    {
        // Arrange
        var item = CreateTemplate("Menu", "<nav></nav>");
        item["ItemId"] = "";
        var recipe = CreateRecipe("Holiday", publish: false, item);
        recipe["Profiles"][0]["ProfileId"] = "";

        // Act
        var context = await RunAsync(recipe);

        // Assert
        Assert.Empty(context.Errors);
        var profile = Assert.Single(await _harness.Store.ListAsync(TestContext.Current.CancellationToken), profile => profile.Name == "Holiday");
        Assert.True(UniqueId.IsValid(profile.ProfileId));
        Assert.True(UniqueId.IsValid(Assert.Single(profile.Items).ItemId));
    }

    private static JsonObject CreateTemplate(string name, string content)
        => new()
        {
            [nameof(ThemeProfileItem.Kind)] = ThemeProfileItemKinds.SiteTemplate,
            [nameof(ThemeProfileItem.Name)] = name,
            [nameof(ThemeProfileItem.Content)] = content,
        };

    private static JsonObject CreateLayer(string name, Type condition, string path)
        => new()
        {
            ["Name"] = name,
            ["LayerRule"] = new JsonObject
            {
                ["Conditions"] = new JsonArray(new JsonObject { ["$type"] = condition is null ? "Gone.Condition, Gone" : $"{condition.FullName}, {condition.Assembly.GetName().Name}", ["Path"] = path }),
            },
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

        await new AppearanceProfilesStep(harness.Importer, harness.HasLayers ? [harness.Layers] : [], NullLogger<AppearanceProfilesStep>.Instance).ExecuteAsync(context);
        await harness.CommitAsync();

        return context;
    }
}
