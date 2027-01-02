namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

internal sealed class ChangeSubmittedEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeSubmitted;

    protected override string DisplayText => "Change Submitted";

    protected override string Description => "Starts when a change is submitted and its risk is scored. " + Input;
}
