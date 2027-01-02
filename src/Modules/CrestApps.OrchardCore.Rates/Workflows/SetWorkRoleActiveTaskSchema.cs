using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Rates.Workflows;

/// <summary>
/// Describes <see cref="SetWorkRoleActiveTask"/>.
/// </summary>
internal sealed class SetWorkRoleActiveTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(SetWorkRoleActiveTask);

    protected override string DisplayText => "Set Work Role Active";

    protected override string Description => "Turns a work role on or off. A role turned off can't be chosen for new work and cards, and still prices what has it.";

    protected override string Category => "Rates";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("WorkRole", WorkflowActivitySchemaBuilders.String("The work role, by id or code. A plain string that supports Liquid."));
        yield return ("Active", WorkflowActivitySchemaBuilders.String("true to turn the role on, false to turn it off. A plain string that supports Liquid."));
    }
}
