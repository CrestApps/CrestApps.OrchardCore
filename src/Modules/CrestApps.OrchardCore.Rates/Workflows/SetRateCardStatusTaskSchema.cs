using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Describes <see cref="SetRateCardStatusTask"/> to CrestApps Recipes.
/// </summary>
internal sealed class SetRateCardStatusTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SetRateCardStatusTask);

    protected override string DisplayText => "Set Rate Card Status";

    protected override string Description => "Activates a draft rate card or retires an active one. An activation that would overlap another active card of the same scope and currency is refused.";

    protected override string Category => "Rates";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("RateCard", WorkflowActivitySchemaBuilders.String("The rate card, by id or name. A plain string that supports Liquid."));
        yield return ("Status", WorkflowActivitySchemaBuilders.String("Active or Retired. A plain string that supports Liquid."));
    }
}
