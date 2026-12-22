using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Workflows;

internal abstract class AgreementBillingEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Input = " Input: AgreementId, Number, Name, Status, Kind, AccountId, StartDate, EndDate, VersionNumber, CollectionMode and InvoiceId (of an overdue invoice).";

    protected override string Category => "Agreements";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class AgreementPaymentSetupMissingEventSchema : AgreementBillingEventSchemaBase
{
    public override string Name => nameof(AgreementPaymentSetupMissingEvent);

    protected override string DisplayText => "Agreement Payment Setup Missing";

    protected override string Description => "Starts when an agreement is charged automatically and its account has no default payment method." + Input;
}

internal sealed class AgreementPaymentSetupCompletedEventSchema : AgreementBillingEventSchemaBase
{
    public override string Name => nameof(AgreementPaymentSetupCompletedEvent);

    protected override string DisplayText => "Agreement Payment Setup Completed";

    protected override string Description => "Starts when the account of an agreement charged automatically has a default payment method again." + Input;
}

internal sealed class AgreementOverdueEventSchema : AgreementBillingEventSchemaBase
{
    public override string Name => nameof(AgreementOverdueEvent);

    protected override string DisplayText => "Agreement Overdue";

    protected override string Description => "Starts when an agreement that was paid up has an overdue invoice." + Input;
}

internal sealed class AgreementPaymentsCurrentEventSchema : AgreementBillingEventSchemaBase
{
    public override string Name => nameof(AgreementPaymentsCurrentEvent);

    protected override string DisplayText => "Agreement Payments Current";

    protected override string Description => "Starts when no invoice of an agreement is overdue any more." + Input;
}
