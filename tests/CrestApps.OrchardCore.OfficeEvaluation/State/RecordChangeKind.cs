namespace CrestApps.OrchardCore.OfficeEvaluation.State;

/// <summary>
/// What happened to a record.
/// </summary>
public enum RecordChangeKind
{
    /// <summary>
    /// It is new.
    /// </summary>
    Added,

    /// <summary>
    /// Some of its facts are different.
    /// </summary>
    Changed,

    /// <summary>
    /// It is gone.
    /// </summary>
    Removed,
}
