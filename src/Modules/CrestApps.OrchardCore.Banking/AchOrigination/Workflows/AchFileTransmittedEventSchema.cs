namespace CrestApps.OrchardCore.Banking.AchOrigination.Workflows;

internal sealed class AchFileTransmittedEventSchema : AchOriginationEventSchemaBase
{
    public override string Name => nameof(AchFileTransmittedEvent);

    protected override string DisplayText => "ACH File Transmitted";

    protected override string Description => "Starts when a bank file was sent to the bank, by the site or by a person who recorded it. Input: FileId, FileName, OriginatorId, OriginatorName, OwnerKind, GroupId, SourceKind, EntryCount, TotalCredits, TotalDebits, Reference and Actor.";
}
