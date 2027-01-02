using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.TimeTracker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// Registers the AI tool that puts tracked time on a draft invoice, when the Time Tracker and the Orchard Core AI Agent
/// feature are on.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(AIFeatureIds.Agent, TimeTrackerConstants.Features.TimeTracker)]
public sealed class TimeBillingAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimeBillingAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TimeBillingAIToolsStartup(IStringLocalizer<TimeBillingAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<InvoicingToolScope>();

        services.AddCoreAITool<AddTimeToInvoiceTool>(AddTimeToInvoiceTool.TheName)
            .WithTitle(S["Add tracked time to an invoice"])
            .WithDescription(S["Lists a person's unbilled tracked time, and adds the chosen entries to a draft invoice at an hourly rate."])
            .WithCategory(S["Invoicing"])
            .AsWrite()
            .RequirePermission(InvoicingPermissions.ManageInvoices)
            .Selectable();
    }
}
