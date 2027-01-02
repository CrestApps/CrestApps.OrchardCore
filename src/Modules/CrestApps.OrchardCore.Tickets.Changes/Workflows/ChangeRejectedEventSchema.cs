namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

internal sealed class ChangeRejectedEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeRejected;

    protected override string DisplayText => "Change Rejected";

    protected override string Description => "Starts when a stage of a change's CAB rejected it. " + Input;
}
