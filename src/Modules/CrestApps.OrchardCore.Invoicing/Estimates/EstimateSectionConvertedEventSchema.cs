using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports.DataSources;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

internal sealed class EstimateSectionConvertedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => "EstimateSectionConvertedEvent";

    protected override string Category => "Invoicing";

    protected override string DisplayText => "Estimate Section Converted";

    protected override string Description => "Starts when a section of an accepted estimate is turned into another record, such as an order or a project";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
