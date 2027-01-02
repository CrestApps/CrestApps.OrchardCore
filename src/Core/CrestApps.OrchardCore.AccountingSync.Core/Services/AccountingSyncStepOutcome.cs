namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// How a try of a sync log entry ended.
/// </summary>
public enum AccountingSyncStepOutcome
{
    /// <summary>
    /// The entry is done.
    /// </summary>
    Done,

    /// <summary>
    /// The entry waits for something to be set up, without using up an attempt.
    /// </summary>
    Wait,

    /// <summary>
    /// The try failed.
    /// </summary>
    Failed,
}
