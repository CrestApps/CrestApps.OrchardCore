using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Agreements.Workflows;

internal abstract class AgreementTypeEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Input = " Input: AgreementTypeId, Name, Kind, TermMonths, Currency and Enabled.";

    protected override string Category => "Agreements";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class AgreementTypeCreatedEventSchema : AgreementTypeEventSchemaBase
{
    public override string Name => nameof(AgreementTypeCreatedEvent);

    protected override string DisplayText => "Agreement Type Created";

    protected override string Description => "Starts when an agreement type is created." + Input;
}

internal sealed class AgreementTypeUpdatedEventSchema : AgreementTypeEventSchemaBase
{
    public override string Name => nameof(AgreementTypeUpdatedEvent);

    protected override string DisplayText => "Agreement Type Updated";

    protected override string Description => "Starts when an agreement type is changed." + Input;
}

internal sealed class AgreementTypeDeletedEventSchema : AgreementTypeEventSchemaBase
{
    public override string Name => nameof(AgreementTypeDeletedEvent);

    protected override string DisplayText => "Agreement Type Deleted";

    protected override string Description => "Starts when an agreement type is deleted." + Input;
}
