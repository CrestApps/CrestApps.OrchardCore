using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

internal sealed class EstimateExpiredEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => "EstimateExpiredEvent";

    protected override string Category => "Invoicing";

    protected override string DisplayText => "Estimate Expired";

    protected override string Description => "Starts when an estimate expires unanswered";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
