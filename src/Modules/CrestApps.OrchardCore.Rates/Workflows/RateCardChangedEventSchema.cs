using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Describes <see cref="RateCardChangedEvent"/> to CrestApps Recipes.
/// </summary>
internal sealed class RateCardChangedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(RateCardChangedEvent);

    protected override string DisplayText => "Rate Card Changed";

    protected override string Description => "Starts when a rate card is added, changed, activated, retired or removed. Input: RateCardId, Name, Currency, ScopeKind, Scope, Status and Change (Created, Updated, Activated, Retired or Deleted). Rate cards hold bill rates only, never cost.";

    protected override string Category => "Rates";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
