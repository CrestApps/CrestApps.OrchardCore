namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// Whether a run says something about the assistant.
/// </summary>
public enum RunStatus
{
    /// <summary>
    /// The run was graded.
    /// </summary>
    Graded,

    /// <summary>
    /// The run ended for a reason that has nothing to do with the assistant, such as a provider that gave no answer. It is
    /// neither passed nor failed.
    /// </summary>
    Invalid,

    /// <summary>
    /// The campaign was stopped in the middle of the run. Only what it cost until then is kept.
    /// </summary>
    Stopped,
}
