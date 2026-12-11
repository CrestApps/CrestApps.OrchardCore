using CrestApps.Core.AI;
using CrestApps.OrchardCore.Addresses.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Addresses;

/// <summary>
/// Registers <c>getAddressFormat</c> whenever the Addresses and Orchard Core AI Agent features are on: how a country
/// writes an address, from the layout the address editor reads. The agents that fill in addresses (the customer agent,
/// for one) name it.
/// </summary>
[Feature(AddressConstants.Feature.ModuleId)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetAddressFormatTool>(GetAddressFormatTool.TheName)
            .WithTitle(S["Get Address Format"])
            .WithDescription(S["Returns how a country writes an address: its fields line by line with their labels, the required ones, its regions and what its postal codes look like."])
            .WithCategory(S["Addresses"])
            .Selectable();
    }
}
