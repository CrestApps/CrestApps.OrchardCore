using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Agreements.Workflows;

internal abstract class AgreementEventSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Input = " Input: AgreementId, Number, Name, Status, Kind, AccountId, StartDate, EndDate (yyyy-MM-dd) and VersionNumber.";

    protected override string Category => "Agreements";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class AgreementCreatedEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementCreatedEvent);

    protected override string DisplayText => "Agreement Created";

    protected override string Description => "Starts when an agreement is created." + Input;
}

internal sealed class AgreementUpdatedEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementUpdatedEvent);

    protected override string DisplayText => "Agreement Updated";

    protected override string Description => "Starts when an agreement is changed." + Input;
}

internal sealed class AgreementDeletedEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementDeletedEvent);

    protected override string DisplayText => "Agreement Deleted";

    protected override string Description => "Starts when an agreement is deleted." + Input;
}

internal sealed class AgreementStatusChangedEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementStatusChangedEvent);

    protected override string DisplayText => "Agreement Status Changed";

    protected override string Description => "Starts when an agreement's state changes; FromStatus holds the earlier state." + Input;
}

internal sealed class AgreementActivatedEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementActivatedEvent);

    protected override string DisplayText => "Agreement Activated";

    protected override string Description => "Starts when an agreement becomes active." + Input;
}

internal sealed class AgreementSuspendedEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementSuspendedEvent);

    protected override string DisplayText => "Agreement Suspended";

    protected override string Description => "Starts when an agreement is suspended." + Input;
}

internal sealed class AgreementExpiringEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementExpiringEvent);

    protected override string DisplayText => "Agreement Expiring";

    protected override string Description => "Starts once when an agreement is within its notice of its end." + Input;
}

internal sealed class AgreementExpiredEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementExpiredEvent);

    protected override string DisplayText => "Agreement Expired";

    protected override string Description => "Starts when an agreement is past its end." + Input;
}

internal sealed class AgreementRenewedEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementRenewedEvent);

    protected override string DisplayText => "Agreement Renewed";

    protected override string Description => "Starts when an agreement is renewed; RenewalId and RenewalNumber name the new version." + Input;
}

internal sealed class AgreementAmendedEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementAmendedEvent);

    protected override string DisplayText => "Agreement Amended";

    protected override string Description => "Starts when an agreement is amended; AmendmentId, Sequence, Reason and Changes (what changed, without prices and costs) describe the change." + Input;
}

internal sealed class AgreementThresholdReachedEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementThresholdReachedEvent);

    protected override string DisplayText => "Agreement Threshold Reached";

    protected override string Description => "Starts once a period when an entitlement passes a share of what it gives; EntitlementId and Percent." + Input;
}

internal sealed class AgreementExhaustedEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementExhaustedEvent);

    protected override string DisplayText => "Agreement Exhausted";

    protected override string Description => "Starts once a period when an entitlement has used all it gives; EntitlementId." + Input;
}

internal sealed class AgreementToppedUpEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementToppedUpEvent);

    protected override string DisplayText => "Agreement Topped Up";

    protected override string Description => "Starts when an entitlement is topped up; EntitlementId, PurchaseId, Amount, From and To." + Input;
}

internal sealed class AgreementMilestoneBillableEventSchema : AgreementEventSchemaBase
{
    public override string Name => nameof(AgreementMilestoneBillableEvent);

    protected override string DisplayText => "Agreement Milestone Billable";

    protected override string Description => "Starts when a fixed-price milestone becomes billable; MilestoneId, MilestoneName and Amount." + Input;
}

internal abstract class AgreementTaskSchemaBase : WorkflowActivitySchemaDefinitionBase
{
    protected const string Liquid = " A plain string that supports Liquid.";

    protected const string ActsForSite = " With nobody signed in it acts for the site: a workflow that anyone can start must check who calls it.";

    protected override string Category => "Agreements";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];
}

internal sealed class ChangeAgreementStatusTaskSchema : AgreementTaskSchemaBase
{
    public override string Name => nameof(ChangeAgreementStatusTask);

    protected override string DisplayText => "Change Agreement Status";

    protected override string Description => "Activates, sends for signature, signs, suspends, resumes or cancels an agreement, by the moves its state allows. Canceling a renewal that hasn't started also turns off the automatic renewal of the agreement it renews: the outputs NoLongerRenewsId and Message say so." + ActsForSite;

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("AgreementId", WorkflowActivitySchemaBuilders.String("The agreement." + Liquid));
        yield return ("Action", WorkflowActivitySchemaBuilders.String("Activate, SendForSignature, Sign, Suspend, Resume or Cancel." + Liquid));
    }
}

internal sealed class RenewAgreementTaskSchema : AgreementTaskSchemaBase
{
    public override string Name => nameof(RenewAgreementTask);

    protected override string DisplayText => "Renew Agreement";

    protected override string Description => "Renews an agreement as a new version with its recurring lines raised by the uplift. Writes AgreementId (the new version) to the workflow output." + ActsForSite;

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("AgreementId", WorkflowActivitySchemaBuilders.String("The agreement." + Liquid));
        yield return ("UpliftPercent", WorkflowActivitySchemaBuilders.String("The uplift in percent; empty uses the agreement's renewal policy." + Liquid));
    }
}

internal sealed class TopUpAgreementTaskSchema : AgreementTaskSchemaBase
{
    public override string Name => nameof(TopUpAgreementTask);

    protected override string DisplayText => "Top Up Agreement";

    protected override string Description => "Buys a top-up of an agreement's entitlement, valid for some months from today." + ActsForSite;

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("AgreementId", WorkflowActivitySchemaBuilders.String("The agreement." + Liquid));
        yield return ("EntitlementId", WorkflowActivitySchemaBuilders.String("The entitlement." + Liquid));
        yield return ("Amount", WorkflowActivitySchemaBuilders.String("The amount in the entitlement's unit (minutes for hours); empty uses its automatic top-up." + Liquid));
        yield return ("ValidMonths", WorkflowActivitySchemaBuilders.String("How many months it is valid; empty uses its automatic top-up." + Liquid));
    }
}
