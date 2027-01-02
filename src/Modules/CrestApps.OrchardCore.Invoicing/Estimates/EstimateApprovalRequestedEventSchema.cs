using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

internal sealed class EstimateApprovalRequestedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => "EstimateApprovalRequestedEvent";

    protected override string Category => "Invoicing";

    protected override string DisplayText => "Estimate Approval Requested";

    protected override string Description => "Starts when an estimate is submitted for approval of its margin or discount";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
