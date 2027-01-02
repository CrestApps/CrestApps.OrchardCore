using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

internal sealed class SubmitEstimateForApprovalTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => "SubmitEstimateForApprovalTask";

    protected override string Category => "Invoicing";

    protected override string DisplayText => "Submit Estimate for Approval";

    protected override string Description => "Submits a draft estimate whose margin or discount crosses a threshold for approval";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("EstimateId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The id of the estimate, a Liquid expression such as {{ Workflow.Input.EstimateId }}.")),
            ("OutputName", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The name the estimate is written under in the workflow output; empty for Estimate.")),
        ];
}
