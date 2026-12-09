using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Addresses.AI;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Addresses.Core.Services;
using CrestApps.OrchardCore.Addresses.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Addresses.AI;

/// <summary>
/// <c>getAddressFormat</c> answers from the layout the address editor reads: the lines, labels and required fields of a
/// country, its regions and its postal codes, by code or by name; it refuses a caller who is not signed in and a country
/// nobody knows.
/// </summary>
public sealed class GetAddressFormatToolTests
{
    [Fact]
    public async Task GetAddressFormat_RefusesACallerWhoIsNotSignedIn()
    {
        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetAddressFormatTool(), Services(signedIn: false), new() { ["country"] = "US" });

        // Assert
        Assert.Equal("You are not allowed to use this function.", result);
    }

    [Fact]
    public async Task GetAddressFormat_GivesTheUnitedStatesLinesLabelsStatesAndZipCodes()
    {
        // Act
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new GetAddressFormatTool(), Services(), new() { ["country"] = "us" }));

        // Assert
        Assert.Equal("US", result.GetProperty("country").GetString());
        var lastLine = result.GetProperty("lines").EnumerateArray().Last().EnumerateArray().ToArray();
        Assert.Equal(new[] { "City", "Region", "PostalCode" }, lastLine.Select(field => field.GetProperty("field").GetString()));
        Assert.Equal("State", lastLine[1].GetProperty("label").GetString());
        Assert.True(lastLine[1].GetProperty("required").GetBoolean());
        Assert.Contains(result.GetProperty("regions").EnumerateArray(), region => region.GetProperty("code").GetString() == "CA");
        Assert.True(result.GetProperty("regionMustBeInList").GetBoolean());
        Assert.False(string.IsNullOrEmpty(result.GetProperty("postalCodePattern").GetString()));
    }

    [Fact]
    public async Task GetAddressFormat_FindsACountryByName_AndRefusesOneNobodyKnows()
    {
        // Act
        var byName = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new GetAddressFormatTool(), Services(), new() { ["country"] = "Germany" }));
        var unknown = await AgentToolTestContext.InvokeAsync(new GetAddressFormatTool(), Services(), new() { ["country"] = "Atlantis" });
        var missing = await AgentToolTestContext.InvokeAsync(new GetAddressFormatTool(), Services(), []);

        // Assert
        Assert.Equal("DE", byName.GetProperty("country").GetString());
        Assert.StartsWith("Nothing was found: 'Atlantis' is not a country", unknown, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was found: give the country", missing, StringComparison.Ordinal);
    }

    [Fact]
    public void AIToolsStartup_RegistersGetAddressFormat_ForTheAddressesFeature()
    {
        // Act
        var services = new ServiceCollection();
        new AIToolsStartup(new PassThroughStringLocalizer<AIToolsStartup>()).ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var tool = Assert.Single(provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools);
        var feature = typeof(AIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), false).Cast<FeatureAttribute>().Single();
        var required = typeof(AIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        Assert.Equal(GetAddressFormatTool.TheName, tool.Key);
        Assert.Equal("Get Address Format", tool.Value.Title);
        Assert.False(tool.Value.RequiresApproval);
        Assert.True(tool.Value.IsSelectable());
        Assert.Equal(AddressConstants.Feature.ModuleId, feature.FeatureName);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
    }

    private static ServiceProvider Services(bool signedIn = true)
    {
        var services = AgentToolTestContext.CreateServices(signedIn);
        var formats = new DefaultAddressFormatProvider();
        var countries = new DefaultCountryService();

        services.AddSingleton<IAddressFormatProvider>(formats);
        services.AddSingleton<ICountryService>(countries);
        services.AddSingleton<IAddressEditorService>(new DefaultAddressEditorService(formats, new DefaultAddressValidator(formats, countries), countries, new PassThroughStringLocalizer<DefaultAddressEditorService>()));

        return services.BuildServiceProvider();
    }
}
