using CrestApps.OrchardCore.Core.Deployments;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Deployments;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using OrchardCore.Deployment;
using OrchardCore.Workflows.Helpers;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

internal sealed class EstimatesDeploymentSource : CrestApps.OrchardCore.Core.Deployments.CatalogDeploymentSourceBase<EstimatesDeploymentStep, Estimate>
{
    private const int PageSize = 500;

    private readonly IEstimateStore _estimates;

    public EstimatesDeploymentSource(IEstimateStore estimates)
        : base(EstimatesDeploymentStep.EntriesName)
    {
        _estimates = estimates;
    }

    protected override async Task<IEnumerable<Estimate>> GetEntriesAsync()
    {
        var entries = new List<Estimate>();

        for (var page = 1; ; page++)
        {
            var result = await _estimates.PageAsync(page, PageSize, new EstimateQuery());

            entries.AddRange(result.Entries);

            if (result.Entries.Count < PageSize)
            {
                return entries;
            }
        }
    }

    protected override JsonObject Export(Estimate entry)
        => InvoicingDocumentExport.Export(entry);
}
