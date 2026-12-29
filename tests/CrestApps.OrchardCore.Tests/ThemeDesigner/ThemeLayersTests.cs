using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using OrchardCore.Rules;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// The layers of a profile say when its widgets show. Every widget is in one the profile has, and visitors get the
/// conditions a layer had when its profile was published.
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
    public async Task SaveAsync_AConditionAfterPublishing_ChangesNothingForVisitorsUntilThePublish()
    {
        // Arrange
        var layer = await _harness.AddLayerAsync();
        Assert.Empty((await _harness.PublishAsync()).Errors);

        // Act
        var changed = _harness.CreateLayer(ThemeDesignHarness.LayerName, new ThemeDesignHarness.PageCondition { Path = "/" }, new ThemeDesignHarness.PageCondition { Path = "/about" });
        changed.ItemId = layer.ItemId;
        Assert.Empty((await _harness.SaveAsync(changed)).Errors);

        // Assert
        Assert.Single((await GetPublishedRulesAsync())[ThemeDesignHarness.LayerName].Conditions);
        Assert.Empty((await _harness.PublishAsync()).Errors);
        Assert.Equal(2, (await GetPublishedRulesAsync())[ThemeDesignHarness.LayerName].Conditions.Count);
    }

    [Fact]
    public async Task SaveAsync_ConditionsWithoutIdentifiers_GetThem()
    {
        // Arrange: as a recipe brings them.
        var item = _harness.CreateLayer();
        item.Properties = new JsonObject
        {
            ["LayerRule"] = new JsonObject
            {
                ["Conditions"] = new JsonArray(new JsonObject { ["$type"] = _group, ["Conditions"] = new JsonArray(new JsonObject { ["$type"] = _page, ["Path"] = "/" }) }),
            },
        };

        // Act
        Assert.Empty((await _harness.SaveAsync(item)).Errors);

        // Assert
        var rule = _harness.Layers.Read(Assert.Single((await _harness.GetContentAsync()).Items)).LayerRule;
        var group = Assert.IsType<ThemeDesignHarness.GroupCondition>(Assert.Single(rule.Conditions));
        string[] ids = [rule.ConditionId, group.ConditionId, Assert.IsType<ThemeDesignHarness.PageCondition>(Assert.Single(group.Conditions)).ConditionId];
        Assert.Equal(3, ids.Where(id => !string.IsNullOrEmpty(id)).Distinct().Count());
    }

    [Theory]
    [InlineData("", "Choose the layer")]
    [InlineData("Nowhere", "'Banner' is in the layer 'Nowhere', which the profile doesn't have.")]
    public async Task SaveAsync_AWidgetWithoutALayerOfTheProfile_IsRefused(string layer, string error)
    {
        // Act
        var result = await _harness.SaveAsync(_harness.CreateWidget("Banner", layer: layer));

        // Assert
        Assert.Contains(error, Assert.Single(result.Errors));
    }

    [Fact]
    public async Task RemoveAsync_ALayerWithWidgets_IsRefusedUntilTheyAreGone()
    {
        // Arrange
        var layer = await _harness.AddLayerAsync();
        var widget = await _harness.SaveAsync(_harness.CreateWidget("Banner"));

        // Act
        var refused = await _harness.Items.RemoveAsync(_harness.ProfileId, layer.ItemId);

        // Assert
        Assert.Contains("because it has these widgets: Banner.", Assert.Single(refused.Errors));
        Assert.Empty((await _harness.Items.RemoveAsync(_harness.ProfileId, widget.Id)).Errors);
        Assert.Empty((await _harness.Items.RemoveAsync(_harness.ProfileId, layer.ItemId)).Errors);
    }

    [Fact]
    public async Task Read_AConditionOfAFeatureThatIsOff_NeverShowsItsWidgetsAndIsRefusedInARecipe()
    {
        // Arrange
        var item = _harness.CreateLayer();
        item.Properties["LayerRule"]["Conditions"] = new JsonArray(new JsonObject { ["$type"] = "Gone.Condition, Gone" });

        // Act
        var result = await _harness.Importer.ImportAsync(new ThemeProfile { Name = "Imported", Items = [item.Clone()] }, publish: false);

        // Assert
        Assert.Null(_harness.Layers.Read(item));
        Assert.Empty(_harness.Layers.GetRules(new ThemeProfileContent([item])));
        Assert.Contains("can't be read", Assert.Single(result.Errors));
    }

    [Fact]
    public async Task ListZones_AZoneOnlyAWidgetNames_IsStillListed()
    {
        // Arrange
        await _harness.AddLayerAsync();
        Assert.Empty((await _harness.SaveTemplateAsync("Layout", ThemeDesignHarness.CompleteLayout.Replace("{% render_body %}", "{% render_section \"Aside\" %}{% render_body %}", StringComparison.Ordinal))).Errors);
        Assert.Empty((await _harness.SaveAsync(_harness.CreateWidget("Banner", "Attic"))).Errors);
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Header", " Header ", "Footer"]));

        // Act
        var zones = await _harness.Zones.ListAsync((await _harness.GetContentAsync()).Items);

        // Assert
        Assert.Equal(["Header", "Footer", "Aside", "Content", "Attic"], zones.Names);
        Assert.True(zones.IsUnknown("attic"));
        Assert.False(zones.IsUnknown("Aside"));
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
        await _harness.AddLayerAsync(profileId: holiday);
        Assert.Empty((await _harness.SaveAsync(_harness.CreateWidget("Saved", "Aside"), holiday)).Errors);
        _harness.SiteWidgets.Add(new() { Zone = "Banner" });
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Header", "Footer", "Aside", "Banner", "Unused"]));

        // Act
        var errors = await _harness.Zones.SaveSiteListAsync(["Header"]);

        // Assert
        Assert.Equal(3, errors.Count);
        Assert.Contains(errors, error => error.StartsWith("'Footer' has to stay", StringComparison.Ordinal) && error.Contains("Standard", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.StartsWith("'Aside' has to stay", StringComparison.Ordinal) && error.Contains("Holiday", StringComparison.Ordinal));
        Assert.Contains(errors, error => error.StartsWith("'Banner' has to stay", StringComparison.Ordinal) && error.Contains("site's own layers", StringComparison.Ordinal));
        Assert.Equal(5, (await _harness.Zones.GetSiteListAsync()).Count);
        Assert.Empty(await _harness.Zones.SaveSiteListAsync(["Header", "Footer", "Aside", "Banner"]));
    }

    private static string GetTypeName(Type type)
        => $"{type.FullName}, {type.Assembly.GetName().Name}";

    private async Task<IReadOnlyDictionary<string, Rule>> GetPublishedRulesAsync()
        => _harness.Layers.GetRules((await _harness.Store.GetPublishedAsync()).Content);
}
