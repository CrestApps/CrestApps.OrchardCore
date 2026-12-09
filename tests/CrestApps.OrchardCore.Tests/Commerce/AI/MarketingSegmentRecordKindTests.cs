using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.RecordTools;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Marketing;
using CrestApps.OrchardCore.Marketing.Drivers;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Settings;
using MarketingAIToolsStartup = CrestApps.OrchardCore.Marketing.AIToolsStartup;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// Customer segments are a writable record kind under Manage marketing: <c>saveRecord</c> replays the segment editor, which
/// now lives on a display driver of the segment itself and checks the segment's rules as the page does (a name, counts and
/// days that are not negative, amounts of zero or more, a two-letter country), and <c>deleteRecord</c> deletes a segment as
/// the page's Delete button does.
/// </summary>
public sealed class MarketingSegmentRecordKindTests
{
    private readonly List<Segment> _segments =
    [
        new Segment
        {
            ItemId = "lapsed",
            Name = "Lapsed buyers",
            Rules = new SegmentRules { LastOrderAtLeastDaysAgo = 90, MinSpent = 200m, Country = "DE" },
        },
    ];

    [Fact]
    public void TheKind_IsWritable_WithTheMarketingPermission()
    {
        // Arrange
        using var services = Build();

        // Act
        var kind = RecordToolHarness.Kinds(services).Value.Kinds["marketingSegment"];
        var feature = typeof(MarketingAIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().Single();

        // Assert
        Assert.True(kind.CanWrite);
        Assert.Equal(MarketingPermissions.ManageMarketing.Name, kind.Permission.Name);
        Assert.Equal(MarketingConstants.Feature, feature.FeatureName);
    }

    [Fact]
    public async Task SaveRecord_AddsASegment_WithTheEditorsNormalization()
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "marketingSegment",
            ["values"] = JsonNode.Parse("""{ "Name": " Big spenders ", "MinSpent": "500.5", "MinOrders": 3, "Country": "us" }"""),
        });

        // Assert
        var created = _segments.Single(segment => segment.Name == "Big spenders");

        Assert.Contains("\"saved\":true", result);
        Assert.Equal(500.5m, created.Rules.MinSpent);
        Assert.Equal(3, created.Rules.MinOrders);
        Assert.Equal("US", created.Rules.Country);
        Assert.False(string.IsNullOrEmpty(created.ItemId));
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), created.CreatedUtc);
    }

    [Theory]
    [InlineData("""{ "Name": "", "MinOrders": 1 }""", "Name the segment")]
    [InlineData("""{ "Name": "Recent", "LastOrderWithinDays": -5 }""", "can't be negative")]
    [InlineData("""{ "Name": "Recent", "MinSpent": "lots" }""", "Enter an amount")]
    [InlineData("""{ "Name": "Recent", "Country": "Germany" }""", "two-letter code")]
    public async Task SaveRecord_RefusesWhatThePageRefuses(string values, string expected)
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "marketingSegment",
            ["values"] = JsonNode.Parse(values),
        });

        // Assert
        Assert.DoesNotContain("\"saved\":true", result);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Single(_segments);
    }

    [Fact]
    public async Task SaveRecord_ChangesASegment_KeepingTheRulesItIsNotGiven()
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "marketingSegment",
            ["id"] = "lapsed",
            ["values"] = JsonNode.Parse("""{ "LastOrderAtLeastDaysAgo": 120 }"""),
        });

        // Assert
        var segment = Assert.Single(_segments);

        Assert.Contains("\"saved\":true", result);
        Assert.Equal(120, segment.Rules.LastOrderAtLeastDaysAgo);
        Assert.Equal(200m, segment.Rules.MinSpent);
        Assert.Equal("DE", segment.Rules.Country);
        Assert.Equal("Lapsed buyers", segment.Name);
        Assert.NotNull(segment.ModifiedUtc);
    }

    [Fact]
    public async Task SaveRecord_WithoutTheMarketingPermission_SavesNothing()
    {
        // Arrange
        using var services = Build((permission, _) => permission.Name != MarketingPermissions.ManageMarketing.Name);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "marketingSegment",
            ["values"] = JsonNode.Parse("""{ "Name": "Everyone" }"""),
        });

        // Assert
        Assert.DoesNotContain("\"saved\":true", result);
        Assert.Single(_segments);
    }

    [Fact]
    public async Task DeleteRecord_DeletesTheSegment()
    {
        // Arrange
        using var services = Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new DeleteRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "marketingSegment",
            ["ids"] = new[] { "lapsed" },
        });

        // Assert
        Assert.Contains("\"deleted\"", result);
        Assert.Empty(_segments);
    }

    private ServiceProvider Build(Func<global::OrchardCore.Security.Permissions.Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        var store = new Mock<ISegmentStore>();

        store.Setup(segments => segments.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(_segments.FirstOrDefault(segment => segment.ItemId == id)));
        store.Setup(segments => segments.CreateAsync(It.IsAny<Segment>(), It.IsAny<CancellationToken>()))
            .Callback((Segment segment, CancellationToken _) => _segments.Add(segment))
            .Returns(ValueTask.CompletedTask);
        store.Setup(segments => segments.UpdateAsync(It.IsAny<Segment>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);
        store.Setup(segments => segments.DeleteAsync(It.IsAny<Segment>(), It.IsAny<CancellationToken>()))
            .Returns((Segment segment, CancellationToken _) => ValueTask.FromResult(_segments.Remove(segment)));

        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<CheckoutSettings>()).Returns(new CheckoutSettings { Currency = "USD" });

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        services.AddLogging();
        services.AddLocalization();
        services.AddMvcCore().AddDataAnnotations();
        services.AddEditorDisplayManagement();
        services.AddScoped<AIRecordScopeChanges>();
        services.AddSingleton(store.Object);
        services.AddSingleton(siteService.Object);
        services.AddSingleton<IClock>(new TestClock(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));
        services.AddScoped<SegmentEditorRules>();
        services.AddScoped<IDisplayDriver<Segment>, SegmentEditDisplayDriver>();

        new MarketingAIToolsStartup(new RecordTestLocalizer<MarketingAIToolsStartup>()).ConfigureServices(services);

        return services.BuildServiceProvider();
    }
}
