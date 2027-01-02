namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// What a run did with one record of the other system. The values are stored, so they never change.
/// </summary>
public enum ImportOutcome
{
    /// <summary>
    /// A record was created here.
    /// </summary>
    Created = 0,

    /// <summary>
    /// The record was here before the import and is used as it is.
    /// </summary>
    Matched = 1,

    /// <summary>
    /// A record an earlier run created was brought up to date.
    /// </summary>
    Updated = 2,

    /// <summary>
    /// Nothing changed since an earlier run.
    /// </summary>
    Unchanged = 3,

    /// <summary>
    /// The record was left out on purpose; the reason says why.
    /// </summary>
    NotCarried = 4,

    /// <summary>
    /// The record changed in the other system and here, so the one here was kept and a person has to look.
    /// </summary>
    Conflict = 5,

    /// <summary>
    /// The record could not be carried because of an error.
    /// </summary>
    Failed = 6,
}
