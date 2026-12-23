using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas;
using CrestApps.OrchardCore.Tickets.Portal;
using CrestApps.OrchardCore.Tickets.Recipes;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets;

/// <summary>
/// Describes the portal settings of ticket fields to CrestApps Recipes.
/// </summary>
[Feature(TicketsConstants.Features.Portal)]
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class PortalRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentFieldSettingsSchema(nameof(TicketFieldCustomerSettings), TicketFieldCustomerSettingsSchema.Build, ContentSettingsSchemaDefinition.FieldTypes);
    }
}
