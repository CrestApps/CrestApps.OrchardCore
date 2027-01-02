namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// Why a person can't be paid yet in the pay run of the current period, or isn't in it.
/// </summary>
public enum PayBlock
{
    /// <summary>
    /// They are on leave, so the run leaves them out.
    /// </summary>
    OnLeave,

    /// <summary>
    /// Their time sheet was not handed in.
    /// </summary>
    TimesheetNotSubmitted,

    /// <summary>
    /// Their time sheet waits for a manager.
    /// </summary>
    TimesheetNotApproved,

    /// <summary>
    /// Their time sheet was sent back to them.
    /// </summary>
    TimesheetRejected,

    /// <summary>
    /// Their pay profile was started and never finished: it has no tax number, no tax election and no way to pay them.
    /// </summary>
    ProfileNotFinished,

    /// <summary>
    /// The numbers of the bank account they are paid to were changed and not verified again.
    /// </summary>
    BankAccountNotVerified,
}
