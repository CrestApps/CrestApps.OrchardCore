using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Quotes;

/// <summary>
/// Links opportunities and estimates when Invoicing Estimates is on.
/// </summary>
[Feature(OmnichannelConstants.Features.Crm)]
[RequireFeatures(InvoicingConstants.Features.Estimates)]
public sealed class OpportunityQuotesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<OpportunityQuoteService>();
        services.AddScoped<IEstimateObserver, OpportunityQuoteObserver>();
        services.AddScoped<ICatalogEntryHandler<Estimate>, OpportunityQuoteHandler>();
        services.AddScoped<IContentHandler, OpportunityQuoteContentHandler>();
        services.AddContentPart<OpportunityPart>().UseDisplayDriver<OpportunityQuotesDisplayDriver>();
    }
}
