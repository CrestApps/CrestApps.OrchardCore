using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

internal sealed class ConvertEstimateSectionTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => "ConvertEstimateSectionTask";

    protected override string Category => "Invoicing";

    protected override string DisplayText => "Convert Estimate Section";

    protected override string Description => "Turns a section of an accepted estimate into another record, such as an order or a project, once";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("EstimateId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The id of the estimate, a Liquid expression such as {{ Workflow.Input.EstimateId }}.")),
            ("SectionId", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The id of the section: its heading line's id, or main for the lines before the first heading. Liquid.")),
            ("Target", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("What to make, such as Order or Project; empty for the one the section names. Liquid.")),
            ("OutputName", new JsonSchemaBuilder().Type(SchemaValueType.String).Description("The name the estimate is written under in the workflow output; empty for Estimate.")),
        ];
}
