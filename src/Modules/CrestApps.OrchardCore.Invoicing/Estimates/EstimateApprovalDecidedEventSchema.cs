using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

internal sealed class EstimateApprovalDecidedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => "EstimateApprovalDecidedEvent";

    protected override string Category => "Invoicing";

    protected override string DisplayText => "Estimate Approval Decided";

    protected override string Description => "Starts when the approval of an estimate is approved or rejected";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
