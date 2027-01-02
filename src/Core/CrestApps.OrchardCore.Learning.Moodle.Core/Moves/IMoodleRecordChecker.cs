namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Compares one kind of record in Moodle with what the site has of it now. It reads the records here themselves, never
/// only what the ledger says of them, and writes nothing.
/// </summary>
public interface IMoodleRecordChecker : IMoodleRecordStage
{
}
