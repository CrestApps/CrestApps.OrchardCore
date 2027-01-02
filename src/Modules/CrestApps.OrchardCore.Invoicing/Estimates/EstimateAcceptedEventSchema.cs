using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

internal sealed class EstimateAcceptedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => "EstimateAcceptedEvent";

    protected override string Category => "Invoicing";

    protected override string DisplayText => "Estimate Accepted";

    protected override string Description => "Starts when the customer accepts an estimate";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
