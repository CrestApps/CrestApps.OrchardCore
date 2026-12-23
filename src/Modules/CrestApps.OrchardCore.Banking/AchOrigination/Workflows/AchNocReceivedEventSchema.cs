namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

internal sealed class AchNocReceivedEventSchema : AchOriginationEventSchemaBase
{
    public override string Name => nameof(AchNocReceivedEvent);

    protected override string DisplayText => "ACH Notice of Change Received";

    protected override string Description => "Starts once for each notice of change the bank sends for an account. Status is Pending when the correction waits to be applied, Applied when the bank account was corrected. DueDate is the day to apply it by. The corrected numbers are never in the input." + ReturnInput;
}
