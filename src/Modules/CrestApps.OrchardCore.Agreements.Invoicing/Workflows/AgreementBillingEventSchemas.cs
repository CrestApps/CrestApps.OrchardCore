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

    protected override string Description => "Starts when no invoice of an agreement is overdue any more. IsPaid is true when what was overdue was paid, and false when an overdue invoice was voided, revised, credited, written off, deleted or given a later due date instead: check it before you let a customer back in." + Input;
}

internal sealed class CheckAgreementPaymentsTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(CheckAgreementPaymentsTask);

    protected override string DisplayText => "Check Agreement Payments";

    protected override string Category => "Agreements";

    protected override string Description => "Asks how the payments of an agreement, or of every agreement of its account, stand now. With Check set to Overdue it ends with Overdue (an invoice is overdue and nothing is on its way for all of it), OnItsWay (what is overdue has a payment on its way), Suspended (none is overdue, but an agreement is suspended) or Clear; with PaymentMethod, with Missing (an agreement in force is charged automatically and its account has nothing to charge) or Clear. Failed: the agreement doesn't exist. It only reads, so it needs no permission.";

    protected override IEnumerable<string> Outcomes => ["Overdue", "OnItsWay", "Suspended", "Missing", "Clear", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("AgreementId", WorkflowActivitySchemaBuilders.String("The agreement. A plain string that supports Liquid."));
        yield return ("Check", WorkflowActivitySchemaBuilders.String("What to look at: Overdue (the default) or PaymentMethod."));
        yield return ("AllOfAccount", WorkflowActivitySchemaBuilders.Boolean("Whether every agreement of the agreement's account counts, not only the agreement. Defaults to false."));
    }
}
