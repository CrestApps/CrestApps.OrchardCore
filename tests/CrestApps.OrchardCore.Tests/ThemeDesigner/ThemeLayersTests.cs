using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Layers.Models;
using OrchardCore.Rules;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// The layers are the site's, shared by the widgets of every profile and those of the site. They can't go while a widget is
/// in them, and a widget whose layer is gone anyway stays in its profile.
/// </summary>
public sealed class ThemeLayersTests : IAsyncLifetime
{
    private static readonly string _group = GetTypeName(typeof(ThemeDesignHarness.GroupCondition));
    private static readonly string _page = GetTypeName(typeof(ThemeDesignHarness.PageCondition));

    private ThemeDesignHarness _harness;

    public async ValueTask InitializeAsync()
        => _harness = await ThemeDesignHarness.CreateAsync();

    public ValueTask DisposeAsync()
        => _harness.DisposeAsync();

    [Fact]
    public async Task ChangeAsync_ALayerOfAPublishedWidget_AppliesWithoutPublishing()
    {
        // Arrange
        await _harness.AddLayerAsync();
        await _harness.SaveAsync(_harness.CreateWidget("Banner"));
        Assert.Empty((await _harness.PublishAsync()).Errors);

        // Act
        var result = await _harness.Layers.ChangeAsync("every PAGE", layer =>
        {
            layer.LayerRule.Conditions.Add(new ThemeDesignHarness.PageCondition { Path = "/about" });

            return true;
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(result.Errors);
        Assert.Equal(2, (await _harness.Layers.GetRulesAsync())[ThemeDesignHarness.LayerName].Conditions.Count);
        Assert.Empty((await _harness.Publisher.GetPlanAsync(_harness.ProfileId, TestContext.Current.CancellationToken)).Changes);
    }

    [Theory]
    [InlineData(" ", "Enter a name")]
    [InlineData("every page", "The site has a layer named 'every page' already.")]
    public async Task AddAsync_WithoutANameOfItsOwn_IsRefused(string name, string error)
    {
        // Arrange
        await _harness.AddLayerAsync();

        // Act
        var result = await _harness.Layers.AddAsync(name, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(error, Assert.Single(result.Errors));
        Assert.Single(await _harness.Layers.ListAsync());
    }

    /// <summary>
    /// The rule editor finds a condition by its identifier, which one that a recipe brought may lack.
    /// </summary>
    [Fact]
    public async Task FindToEditAsync_ConditionsWithoutIdentifiers_GiveThemOnesThatStay()
    {
        // Arrange
        SetStoredConditions(new JsonObject { ["$type"] = _group, ["Conditions"] = new JsonArray(new JsonObject { ["$type"] = _page, ["Path"] = "/" }) });

        // Act
        var opened = GetIds((await _harness.Layers.FindToEditAsync(ThemeDesignHarness.LayerName, TestContext.Current.CancellationToken)).Rule);
        var stored = GetIds((await _harness.Layers.FindAsync(ThemeDesignHarness.LayerName, TestContext.Current.CancellationToken)).Rule);

        // Assert
        Assert.Equal(3, opened.Where(id => !string.IsNullOrEmpty(id)).Distinct().Count());
        Assert.Equal(opened, stored);

        static string[] GetIds(Condition condition)
            => [condition.ConditionId, .. (condition as ConditionGroup)?.Conditions.SelectMany(GetIds) ?? []];
    }

    [Theory]
    [InlineData("", "Choose the layer")]
    [InlineData("Nowhere", "'Banner' is in the layer 'Nowhere', which the site doesn't have.")]
    public async Task SaveAsync_AWidgetWithoutALayerOfTheSite_IsRefused(string layer, string error)
    {
        // Act
        var result = await _harness.SaveAsync(_harness.CreateWidget("Banner", layer: layer));

        // Assert
        Assert.Contains(error, Assert.Single(result.Errors));
    }

    [Fact]
    public async Task DeleteAsync_ALayerOfWidgets_IsRefusedUntilNoneIsLeft()
    {
        // Arrange: a widget that is only in the published version of one profile, one in another profile, and one of the site.
        await _harness.AddLayerAsync();
        await _harness.AddLayerAsync("Home page");
        var banner = _harness.CreateWidget("Banner");
        banner.ItemId = (await _harness.SaveAsync(banner)).Id;
        Assert.Empty((await _harness.PublishAsync()).Errors);
        var moved = _harness.CreateWidget("Banner", layer: "Home page");
        moved.ItemId = banner.ItemId;
        Assert.Empty((await _harness.SaveAsync(moved)).Errors);
        var holiday = await _harness.CreateProfileAsync("Holiday");
        var greeting = (await _harness.SaveAsync(_harness.CreateWidget("Greeting", layer: "EVERY PAGE"), holiday)).Id;
        _harness.SiteWidgets.Add(new() { Zone = "Footer", Layer = ThemeDesignHarness.LayerName });

        // Act
        var layer = await _harness.Layers.FindAsync(ThemeDesignHarness.LayerName, TestContext.Current.CancellationToken);
        var refused = await _harness.Layers.DeleteAsync(ThemeDesignHarness.LayerName, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(
            [new ThemeLayerProfile(holiday, "Holiday", IsSaved: true, IsPublished: false), new ThemeLayerProfile(_harness.ProfileId, "Standard", IsSaved: false, IsPublished: true)],
            layer.Profiles);
        Assert.Equal(1, layer.SiteWidgetCount);
        Assert.Contains(refused.Errors, error => error.Contains("widgets of these profiles are in it: Holiday, Standard.", StringComparison.Ordinal));
        Assert.Equal(2, refused.Errors.Count);

        // Act: free it.
        _harness.SiteWidgets.Clear();
        Assert.Empty((await _harness.Items.RemoveAsync(holiday, greeting, TestContext.Current.CancellationToken)).Errors);
        await _harness.CommitAsync();
        Assert.Contains(": Standard.", Assert.Single((await _harness.Layers.DeleteAsync(ThemeDesignHarness.LayerName, TestContext.Current.CancellationToken)).Errors));
        Assert.Empty((await _harness.PublishAsync()).Errors);

        // Assert
        Assert.Empty((await _harness.Layers.DeleteAsync(ThemeDesignHarness.LayerName, TestContext.Current.CancellationToken)).Errors);
        Assert.Equal(["Home page"], await _harness.Layers.GetNamesAsync());
        Assert.Null(await _harness.Layers.DeleteAsync(ThemeDesignHarness.LayerName, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Visitors see the published version of a widget of the site, also while its draft is in another layer.
    /// </summary>
    [Fact]
    public async Task DeleteAsync_ALayerOfAPublishedSiteWidgetWhoseDraftMoved_IsRefused()
    {
        // Arrange
        await _harness.AddLayerAsync();
        await _harness.AddLayerAsync("Home page");
        await _harness.AddLayerAsync("Members");
        AddSiteWidget("moved", ThemeDesignHarness.LayerName, published: true, latest: false);
        AddSiteWidget("moved", "Home page", published: false, latest: true);
        AddSiteWidget("edited", "Members", published: true, latest: false);
        AddSiteWidget("edited", "Members", published: false, latest: true);
        AddSiteWidget("edited", "Members", published: false, latest: false);

        // Act
        var layers = await _harness.Layers.ListAsync();
        var refused = await _harness.Layers.DeleteAsync(ThemeDesignHarness.LayerName, TestContext.Current.CancellationToken);

        // Assert: a widget whose draft is in the same layer counts once.
        Assert.Equal([(ThemeDesignHarness.LayerName, 1), ("Home page", 1), ("Members", 1)], layers.Select(layer => (layer.Name, layer.SiteWidgetCount)));
        Assert.Contains("1 of the site's own widgets is in it", Assert.Single(refused.Errors));

        void AddSiteWidget(string id, string layer, bool published, bool latest)
            => _harness.SiteWidgets.Add(new() { Zone = "Footer", Layer = layer, ContentItem = new() { ContentItemId = id, Published = published, Latest = latest } });
    }

    /// <summary>
    /// Publishing and restoring go on without the widgets of a layer that is gone, but say which ones no page shows.
    /// </summary>
    [Fact]
    public async Task PublishAndRestore_WidgetsInALayerThatIsGone_AreNamedAndNotInTheWay()
    {
        // Arrange: the first version has two widgets in the layer that is deleted later, and one that isn't meant to show.
        await _harness.AddLayerAsync();
        await _harness.AddLayerAsync("Home page");
        await _harness.SaveAsync(_harness.CreateWidget("Banner"));
        await _harness.SaveAsync(_harness.CreateWidget("Hours", layer: "EVERY PAGE"));
        await _harness.SaveAsync(_harness.CreateWidget("Welcome", layer: "Home page"));
        var whole = await _harness.PublishAsync();
        var first = (await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 1, TestContext.Current.CancellationToken)).Versions[0].VersionId;
        await _harness.SiteLayers.UpdateAsync(new LayersDocument { Layers = [.. (await _harness.SiteLayers.GetLayersAsync()).Layers.Where(layer => layer.Name == "Home page")] });
        await _harness.SaveTemplateAsync("Menu", "<ul></ul>");

        // Act
        var plan = await _harness.Publisher.GetPlanAsync(_harness.ProfileId, TestContext.Current.CancellationToken);
        var published = await _harness.PublishAsync();
        var restored = await _harness.Publisher.RestoreAsync(first, publish: false, cancellationToken: TestContext.Current.CancellationToken);
        await _harness.CommitAsync();
        var restoredAndPublished = await _harness.Publisher.RestoreAsync(first, publish: true, cancellationToken: TestContext.Current.CancellationToken);
        await _harness.CommitAsync();
        var restoredAgain = await _harness.Publisher.RestoreAsync(first, publish: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(whole.Warnings);
        Assert.True(plan.CanPublish);
        Assert.All([plan.Warnings, published.Warnings, restored.Warnings, restoredAndPublished.Warnings, restoredAgain.Warnings], warnings =>
        {
            var warning = Assert.Single(warnings);
            Assert.Contains("doesn't have the layer 'Every page'", warning);
            Assert.Contains("Banner, Hours", warning);
            Assert.DoesNotContain("Welcome", warning);
        });
        Assert.All([published, restored, restoredAndPublished, restoredAgain], result => Assert.Empty(result.Errors));
    }

    /// <summary>
    /// Orchard Core's own page only looks at the site's widgets before it deletes a layer.
    /// </summary>
    [Fact]
    public async Task ALayerThatIsGone_LeavesItsWidgetsInTheProfileAndNothingFails()
    {
        // Arrange: two published versions, the first with the widget in a layer that is deleted later.
        await _harness.AddLayerAsync();
        await _harness.AddLayerAsync("Home page");
        var banner = _harness.CreateWidget("Banner");
        banner.ItemId = (await _harness.SaveAsync(banner)).Id;
        Assert.Empty((await _harness.PublishAsync()).Errors);
        var moved = _harness.CreateWidget("Banner", layer: "Home page");
        moved.ItemId = banner.ItemId;
        Assert.Empty((await _harness.SaveAsync(moved)).Errors);
        Assert.Empty((await _harness.PublishAsync()).Errors);
        await _harness.SiteLayers.UpdateAsync(new LayersDocument());

        // Act: another zone, still in the layer that is gone.
        var inAnotherZone = _harness.CreateWidget("Banner", "Header", layer: "Home page");
        inAnotherZone.ItemId = banner.ItemId;
        var saved = await _harness.SaveAsync(inAnotherZone);
        var published = await _harness.PublishAsync();
        var itemVersions = await _harness.Items.ListVersionsAsync(_harness.ProfileId, banner.ItemId, 0, 10, TestContext.Current.CancellationToken);
        var rolledBack = await _harness.Items.RollBackAsync(itemVersions.Versions[^1].VersionId, TestContext.Current.CancellationToken);
        await _harness.CommitAsync();
        var versions = await _harness.Publisher.ListVersionsAsync(_harness.ProfileId, 0, 10, TestContext.Current.CancellationToken);
        var restored = await _harness.Publisher.RestoreAsync(versions.Versions[^1].VersionId, publish: true, cancellationToken: TestContext.Current.CancellationToken);
        await _harness.CommitAsync();

        // Assert
        Assert.Empty(saved.Errors.Concat(published.Errors).Concat(rolledBack.Errors).Concat(restored.Errors));
        Assert.Equal(ThemeDesignHarness.LayerName, Assert.Single(_harness.Widgets.List((await _harness.Store.GetPublishedAsync(TestContext.Current.CancellationToken)).Content)).Widget.Layer);
        Assert.False(await _harness.Layers.ExistsAsync(ThemeDesignHarness.LayerName));
        Assert.Empty(await _harness.Layers.GetRulesAsync());
    }

    /// <summary>
    /// All layers are one document, and a condition of a feature that is off is read without its settings.
    /// </summary>
    [Fact]
    public async Task SavingALayer_WhileAnotherCantBeRead_IsRefusedSoItsSettingsAreKept()
    {
        // Arrange
        SetStoredConditions(new JsonObject { ["$type"] = "Gone.Condition, Gone", ["Secret"] = "kept" });
        var before = _harness.SiteLayers.Stored;

        // Act
        var added = await _harness.Layers.AddAsync("Home page", null, TestContext.Current.CancellationToken);
        var changed = await _harness.Layers.ChangeAsync(ThemeDesignHarness.LayerName, _ => true, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("would lose its settings", Assert.Single(added.Errors));
        Assert.Contains("would lose its settings", Assert.Single(changed.Errors));
        Assert.Equal(before, _harness.SiteLayers.Stored);
        Assert.Null((await _harness.Layers.FindToEditAsync(ThemeDesignHarness.LayerName, TestContext.Current.CancellationToken)).Rule);
        Assert.Empty(await _harness.Layers.GetRulesAsync());

        // The way out, when nobody needs it.
        Assert.Empty((await _harness.Layers.DeleteAsync(ThemeDesignHarness.LayerName, TestContext.Current.CancellationToken)).Errors);
        Assert.Empty((await _harness.Layers.AddAsync("Home page", null, TestContext.Current.CancellationToken)).Errors);
    }

    [Fact]
    public async Task ListZones_AZoneOnlyAWidgetNames_IsStillListed()
    {
        // Arrange
        await _harness.AddLayerAsync();
        Assert.Empty((await _harness.SaveTemplateAsync("Layout", ThemeDesignHarness.CompleteLayout.Replace("{% render_body %}", "{% render_section \"Aside\" %}{% render_body %}", StringComparison.Ordinal))).Errors);
        Assert.Empty((await _harness.SaveAsync(_harness.CreateWidget("Banner", "Attic"))).Errors);
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Header", " Header ", "Footer"], TestContext.Current.CancellationToken));

        // Act
        var zones = await _harness.Zones.GetZonesAsync((await _harness.GetContentAsync()).Items);

        // Assert
        Assert.Equal(["Header", "Footer", "Aside", "Content", "Attic"], zones.Names);
        Assert.False(zones.IsShown("attic"));
        Assert.True(zones.IsShown("Aside"));
    }

    // The site's list names the Footer zone for its theme. A layout of the profile without it never shows what is in it.
    [Fact]
    public async Task ListZones_AZoneOfTheSitesListTheLayoutDoesNotShow_IsNamed_AndPublishingSaysSo()
    {
        // Arrange
        await _harness.AddLayerAsync();
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Header", "Footer"], TestContext.Current.CancellationToken));
        Assert.Empty((await _harness.SaveTemplateAsync("Layout", ThemeDesignHarness.CompleteLayout.Replace("{% render_body %}", "{% render_section \"Header\" %}{% render_body %}", StringComparison.Ordinal))).Errors);
        Assert.Empty((await _harness.SaveAsync(_harness.CreateWidget("Banner", "Header"))).Errors);
        Assert.Empty((await _harness.SaveAsync(_harness.CreateWidget("Closing", "Footer"))).Errors);

        // Act
        var zones = await _harness.Zones.GetZonesAsync((await _harness.GetContentAsync()).Items);
        var plan = await _harness.Publisher.GetPlanAsync(_harness.ProfileId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["Header", "Content"], zones.Shown);
        Assert.True(plan.CanPublish);
        var warning = Assert.Single(plan.Warnings);
        Assert.Contains("Closing", warning, StringComparison.Ordinal);
        Assert.DoesNotContain("Banner", warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveSiteListAsync_AZoneWithWidgets_IsRefusedAndSaysWhose()
    {
        // Arrange: one in the profile as it is published, one in another profile, one of the site's own.
        await _harness.AddLayerAsync();
        var published = _harness.CreateWidget("Published", "Footer");
        published.ItemId = (await _harness.SaveAsync(published)).Id;
        Assert.Empty((await _harness.PublishAsync()).Errors);
        var moved = _harness.CreateWidget("Published", "Header");
        moved.ItemId = published.ItemId;
        Assert.Empty((await _harness.SaveAsync(moved)).Errors);

        var holiday = await _harness.CreateProfileAsync("Holiday");
        Assert.Empty((await _harness.SaveAsync(_harness.CreateWidget("Saved", "Aside"), holiday)).Errors);
        _harness.SiteWidgets.Add(new() { Zone = "Banner" });
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Header", "Footer", "Aside", "Banner", "Unused"], TestContext.Current.CancellationToken));

        // Act
        var errors = await _harness.Zones.SaveSiteListAsync(["Header"], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(3, errors.Count);
        Assert.Contains(errors, error => error.StartsWith("'Footer' has to stay", StringComparison.Ordinal) && error.Contains("Standard", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.StartsWith("'Aside' has to stay", StringComparison.Ordinal) && error.Contains("Holiday", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.StartsWith("'Banner' has to stay", StringComparison.Ordinal) && error.Contains("site's own widgets", StringComparison.Ordinal));
        Assert.Equal(5, (await _harness.Zones.GetSiteListAsync(TestContext.Current.CancellationToken)).Count);
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Header", "Footer", "Aside", "Banner"], TestContext.Current.CancellationToken));
    }

    private static string GetTypeName(Type type)
        => $"{type.FullName}, {type.Assembly.GetName().Name}";

    // As a recipe or a feature that is off now left them.
    private void SetStoredConditions(params JsonNode[] conditions)
        => _harness.SiteLayers.Stored = new JsonObject
        {
            [nameof(LayersDocument.Layers)] = new JsonArray(new JsonObject
            {
                [nameof(Layer.Name)] = ThemeDesignHarness.LayerName,
                [nameof(Layer.LayerRule)] = new JsonObject { ["Conditions"] = new JsonArray(conditions) },
            }),
        }.ToJsonString();

    [Fact]
    public async Task ListPageAsync_GivesOnePageOfWhatTheSearchFinds_AndCountsAll()
    {
        // Arrange
        await _harness.AddLayerAsync("Members 1");
        await _harness.AddLayerAsync("Members 2");
        await _harness.AddLayerAsync("Always");

        // Act
        var page = await _harness.Layers.ListPageAsync("members", 1, 5, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, page.TotalCount);
        Assert.Equal("Members 2", Assert.Single(page.Entries).Name);
    }
}
