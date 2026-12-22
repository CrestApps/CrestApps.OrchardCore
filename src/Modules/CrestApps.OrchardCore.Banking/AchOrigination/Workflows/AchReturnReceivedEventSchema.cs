namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

internal sealed class AchReturnReceivedEventSchema : AchOriginationEventSchemaBase
{
    public override string Name => nameof(AchReturnReceivedEvent);

    protected override string DisplayText => "ACH Return Received";

    protected override string Description => "Starts once for each return the bank sends. Kind is Return, DishonoredReturn or ContestedReturn; Status is Applied when the payment was marked returned, NeedsReview when a person has to look, or Unmatched when no payment has the trace number." + ReturnInput;
}
