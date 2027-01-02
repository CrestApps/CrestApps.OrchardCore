namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// Why a command on a time approval was refused. The codes are part of the API, so they never change.
/// </summary>
public static class TimeApprovalErrors
{
    /// <summary>The approval or the person doesn't exist.</summary>
    public const string NotFound = "not-found";

    /// <summary>The period is approved already.</summary>
    public const string AlreadyApproved = "already-approved";

    /// <summary>The period isn't submitted or approved, so there is nothing to recall.</summary>
    public const string NotApproved = "not-approved";

    /// <summary>A period submitted later also covers this time, so that one is recalled first.</summary>
    public const string CoveredByLaterPeriod = "covered-by-later-period";

    /// <summary>A billable item of the period is on an invoice, so it can't be recalled; correct it by a reversal.</summary>
    public const string AlreadyInvoiced = "already-invoiced";

    /// <summary>The period's time can't change.</summary>
    public const string EntryLocked = "entry-locked";

    /// <summary>The period has time still running.</summary>
    public const string OpenEntries = "open-entries";

    /// <summary>A day of the period has more than 24 hours of time, or an entry is longer than 24 hours.</summary>
    public const string OverDay = "over-24h";

    /// <summary>The period isn't open for submission.</summary>
    public const string NotOpen = "not-open";

    /// <summary>The person may not do it.</summary>
    public const string Forbidden = "forbidden";

    /// <summary>The period waits for its approval request, so only the request's approvers decide it.</summary>
    public const string RequestPending = "request-pending";

    /// <summary>Approvals refused the request.</summary>
    public const string RequestRefused = "request-refused";

    /// <summary>Someone else is changing the period.</summary>
    public const string Busy = "busy";
}
