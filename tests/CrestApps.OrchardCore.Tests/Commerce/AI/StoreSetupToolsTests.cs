using CrestApps.OrchardCore.Orders;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Agent.RecordTools;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Shipping;
using CrestApps.OrchardCore.Shipping.AI;
using CrestApps.OrchardCore.Shipping.Drivers;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Entities;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using ShippingAIToolsStartup = CrestApps.OrchardCore.Shipping.AIToolsStartup;

namespace CrestApps.OrchardCore.Tests.Commerce.AI;

/// <summary>
/// The store setup tools of M1 (issue #1412): a zone's shipping methods are added, changed and removed with the method
/// editor's rules under Manage shipping; the shipping zone kind is written by replaying the zone editor; one store email
/// template is changed with the email page's Liquid check under Manage orders.
/// </summary>
public sealed class StoreSetupToolsTests
{
    private readonly InMemoryRecordManager<ShippingZone> _zones = new();

    public StoreSetupToolsTests()
    {
        var zone = new ShippingZone { ItemId = "domestic", Name = "Domestic", Countries = ["US"] };
        var flat = new ShippingMethod { MethodId = "standard", Name = "Standard", ProviderName = ShippingConstants.Providers.Flat, Position = 0 };

        flat.Put(new FlatRateSettings { Amount = 5, PerItemAmount = 1 });
        zone.Methods.Add(flat);
        _zones.Items.Add(zone);
    }

    public static TheoryData<string> ShippingToolNames => new()
    {
        SaveShippingMethodTool.TheName,
        DeleteShippingMethodTool.TheName,
    };

    [Theory]
    [MemberData(nameof(ShippingToolNames))]
    public async Task ShippingTool_RefusesACallerWhoIsNotSignedIn_OrWithoutManageShipping(string toolName)
    {
        // Arrange
        using var anonymous = BuildShipping(signedIn: false);
        using var notAllowed = BuildShipping(authorize: (permission, _) => permission.Name != ShippingPermissions.ManageShipping.Name);
        var arguments = new Dictionary<string, object> { ["zoneId"] = "domestic", ["methodId"] = "standard" };

        // Act
        var first = await AgentToolTestContext.InvokeAsync(CreateShippingTool(toolName), anonymous, arguments);
        var second = await AgentToolTestContext.InvokeAsync(CreateShippingTool(toolName), notAllowed, arguments);

        // Assert
        Assert.Equal(ShippingAIToolBase.NotAllowedMessage, first);
        Assert.Equal(ShippingAIToolBase.NotAllowedMessage, second);
        Assert.Single(_zones.Items[0].Methods);
        Assert.Empty(_zones.Updated);
    }

    [Fact]
    public async Task SaveShippingMethod_AddsATableRateMethod_WithItsRows()
    {
        // Arrange
        using var services = BuildShipping();

        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveShippingMethodTool(), services, new()
        {
            ["zoneId"] = "domestic",
            ["provider"] = "Table",
            ["name"] = "By weight",
            ["tableRate"] = JsonNode.Parse("""{ "basis": "Weight", "rows": [ { "from": 5, "amount": 12 }, { "from": 0, "amount": 6 } ] }"""),
        }));

        // Assert
        var method = _zones.Items[0].Methods.Single(item => item.Name == "By weight");
        var settings = method.GetOrCreate<TableRateSettings>();

        Assert.True(json.GetProperty("created").GetBoolean());
        Assert.Equal(ShippingConstants.Providers.Table, method.ProviderName);
        Assert.Equal(1, method.Position);
        Assert.Equal([0m, 5m], settings.Rows.Select(row => row.From));
        Assert.Single(_zones.Updated);
    }

    [Fact]
    public async Task SaveShippingMethod_ChangesTheName_AndKeepsTheRateSettings()
    {
        // Arrange
        using var services = BuildShipping();

        // Act
        await AgentToolTestContext.InvokeAsync(new SaveShippingMethodTool(), services, new()
        {
            ["zoneId"] = "domestic",
            ["methodId"] = "standard",
            ["name"] = "Ground",
            ["classSurcharges"] = JsonNode.Parse("""{ "Bulky": 15 }"""),
        });

        // Assert
        var method = Assert.Single(_zones.Items[0].Methods);

        Assert.Equal("Ground", method.Name);
        Assert.Equal(5, method.GetOrCreate<FlatRateSettings>().Amount);
        Assert.Equal(15, method.ClassSurcharges["Bulky"]);
    }

    [Theory]
    [InlineData("""{ "zoneId": "domestic", "methodId": "standard", "flatRate": { "amount": -1 } }""", "Amounts can't be negative")]
    [InlineData("""{ "zoneId": "domestic", "methodId": "standard", "provider": "Free" }""", "keeps its provider")]
    [InlineData("""{ "zoneId": "domestic", "methodId": "standard", "tableRate": { "rows": [] } }""", "is for another provider")]
    [InlineData("""{ "zoneId": "domestic", "provider": "Table", "name": "Empty" }""", "Add at least one row")]
    [InlineData("""{ "zoneId": "domestic", "name": "No provider" }""", "needs a provider")]
    [InlineData("""{ "zoneId": "nowhere", "provider": "Flat", "name": "X" }""", "no shipping zone has the id 'nowhere'")]
    public async Task SaveShippingMethod_RefusesWhatTheEditorRefuses_AndSavesNothing(string arguments, string expected)
    {
        // Arrange
        using var services = BuildShipping();
        var values = JsonNode.Parse(arguments).AsObject().ToDictionary(pair => pair.Key, pair => (object)pair.Value?.DeepClone());

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveShippingMethodTool(), services, values);

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Equal(5, Assert.Single(_zones.Items[0].Methods).GetOrCreate<FlatRateSettings>().Amount);
        Assert.Empty(_zones.Updated);
    }

    [Fact]
    public async Task DeleteShippingMethod_RemovesTheMethodFromItsZone()
    {
        // Arrange
        using var services = BuildShipping();

        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new DeleteShippingMethodTool(), services, new()
        {
            ["zoneId"] = "domestic",
            ["methodId"] = "standard",
        }));

        // Assert
        Assert.True(json.GetProperty("deleted").GetBoolean());
        Assert.Empty(_zones.Items[0].Methods);
    }

    [Fact]
    public async Task ShippingZoneKind_IsWritable_ThroughTheZoneEditor_AndKeepsTheMethods()
    {
        // Arrange
        using var services = BuildShipping(withZoneKind: true);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveRecordTool(RecordToolHarness.Kinds(services)), services, new()
        {
            ["kind"] = "shippingZone",
            ["id"] = "domestic",
            ["values"] = JsonNode.Parse("""{ "Countries": ["us", "CA"], "RestOfWorld": false }"""),
        });

        // Assert
        Assert.True(RecordToolHarness.Kinds(services).Value.Kinds["shippingZone"].CanWrite);
        Assert.Contains("\"saved\":true", result);
        Assert.Equal(["US", "CA"], _zones.Items[0].Countries);
        Assert.Equal("standard", Assert.Single(_zones.Items[0].Methods).MethodId);
    }

    [Fact]
    public async Task SaveStoreEmailTemplate_ChangesOneTemplate_AndKeepsTheOthers()
    {
        // Arrange
        var site = new SiteSettings();
        site.Put(new OrderEmailTemplateSettings
        {
            Templates = new(StringComparer.Ordinal)
            {
                ["OrderShipped"] = new CommerceEmailTemplate { IsEnabled = true, Subject = "On its way", Body = "{{ Content }}" },
            },
        });
        using var services = BuildEmails(site);

        // Act
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SaveStoreEmailTemplateTool(), services, new()
        {
            ["kind"] = "OrderPlaced",
            ["enabled"] = true,
            ["subject"] = "Thanks for order {{ Order.Number }}",
        }));

        // Assert
        var settings = site.As<OrderEmailTemplateSettings>();

        Assert.True(json.GetProperty("enabled").GetBoolean());
        Assert.Equal("Thanks for order {{ Order.Number }}", settings.Templates["OrderPlaced"].Subject);
        Assert.Equal("{{ Content }}", settings.Templates["OrderPlaced"].Body);
        Assert.Equal("On its way", settings.Templates["OrderShipped"].Subject);
    }

    [Theory]
    [InlineData("OrderPlaced", "{% if %}", "doesn't parse")]
    [InlineData("Unknown", "Hello", "is not an email kind")]
    public async Task SaveStoreEmailTemplate_RefusesBadLiquid_AndUnknownKinds(string kind, string subject, string expected)
    {
        // Arrange
        var site = new SiteSettings();
        using var services = BuildEmails(site);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveStoreEmailTemplateTool(), services, new()
        {
            ["kind"] = kind,
            ["subject"] = subject,
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Null(site.As<OrderEmailTemplateSettings>()?.Templates?.GetValueOrDefault(kind));
    }

    [Fact]
    public async Task SaveStoreEmailTemplate_RefusesACallerWithoutManageOrders()
    {
        // Arrange
        var site = new SiteSettings();
        using var services = BuildEmails(site, (permission, _) => permission.Name != OrderPermissions.ManageOrders.Name);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveStoreEmailTemplateTool(), services, new() { ["kind"] = "OrderPlaced", ["subject"] = "Hi" });

        // Assert
        Assert.Equal(OrdersAIToolBase.NotAllowedMessage, result);
    }

    private static AIFunction CreateShippingTool(string toolName)
        => toolName == SaveShippingMethodTool.TheName ? new SaveShippingMethodTool() : new DeleteShippingMethodTool();

    private ServiceProvider BuildShipping(bool signedIn = true, Func<Permission, object, bool> authorize = null, bool withZoneKind = false)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        services.AddLogging();
        services.AddLocalization();
        services.AddSingleton<INamedCatalogManager<ShippingZone>>(_zones);
        services.AddScoped<ShippingMethodRules>();

        foreach (var name in new[] { ShippingConstants.Providers.Flat, ShippingConstants.Providers.Table, ShippingConstants.Providers.Free })
        {
            var provider = new Mock<IShippingRateProvider>();
            provider.SetupGet(item => item.Name).Returns(name);
            provider.SetupGet(item => item.DisplayName).Returns(new Microsoft.Extensions.Localization.LocalizedString(name, name));
            services.AddSingleton(provider.Object);
        }

        if (withZoneKind)
        {
            var countries = new Mock<ICountryService>();
            countries.Setup(service => service.GetCountriesAsync()).ReturnsAsync([]);

            services.AddMvcCore().AddDataAnnotations();
            services.AddEditorDisplayManagement();
            services.AddScoped<AIRecordScopeChanges>();
            services.AddSingleton(countries.Object);
            services.AddSingleton(Mock.Of<IAddressFormatProvider>());
            services.AddScoped<IDisplayDriver<ShippingZone>, ShippingZoneDisplayDriver>();

            new ShippingAIToolsStartup(new RecordTestLocalizer<ShippingAIToolsStartup>()).ConfigureServices(services);
        }

        return services.BuildServiceProvider();
    }

    private static ServiceProvider BuildEmails(ISite site, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.LoadSiteSettingsAsync()).ReturnsAsync(site);
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site);
        services.AddSingleton(siteService.Object);
        services.Configure<CommerceEmailOptions>(options =>
        {
            options.AddKind(new CommerceEmailKind("OrderPlaced", LocalizationSource.Create("Order placed")));
            options.AddKind(new CommerceEmailKind("OrderShipped", LocalizationSource.Create("Order shipped")));
        });

        return services.BuildServiceProvider();
    }
}
