using CrestApps.OrchardCore.TimeTracker.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.ViewModels;

/// <summary>
/// The Time Approvals list: a search in the person's name and a status filter.
/// </summary>
public class TimeApprovalsIndexViewModel
{
    /// <summary>
    /// Gets or sets the search text, a person's name.
    /// </summary>
    public string Q { get; set; }

    /// <summary>
    /// Gets or sets the status filter, the name of a <see cref="TimeApprovalStatus"/>.
    /// </summary>
    public string Status { get; set; }

    /// <summary>
    /// Gets or sets the statuses to filter by.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> StatusOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the rows.
    /// </summary>
    [BindNever]
    public AdminListContext<TimeApproval> List { get; set; }
}

/// <summary>
/// The page of one time approval.
/// </summary>
public class TimeApprovalDisplayViewModel
{
    /// <summary>
    /// Gets or sets the approval.
    /// </summary>
    public TimeApproval Approval { get; set; }

    /// <summary>
    /// Gets or sets the page's cards, built by the display drivers of the approval.
    /// </summary>
    public IShape Shape { get; set; }

    /// <summary>
    /// Gets or sets whether the viewer may submit it: it is their own and open.
    /// </summary>
    public bool CanSubmit { get; set; }

    /// <summary>
    /// Gets or sets whether the viewer may recall it.
    /// </summary>
    public bool CanRecall { get; set; }

    /// <summary>
    /// Gets or sets whether the viewer may post it again.
    /// </summary>
    public bool CanPost { get; set; }

    /// <summary>
    /// Gets or sets the page where its approvers decide, while it waits for them.
    /// </summary>
    public string RequestUrl { get; set; }
}

/// <summary>
/// A person's week (or pay period) of time, with what can be done with it.
/// </summary>
public class MyWeekViewModel
{
    /// <summary>
    /// Gets or sets the approval of the period, or <see langword="null"/> when it was never submitted.
    /// </summary>
    public TimeApproval Approval { get; set; }

    /// <summary>
    /// Gets or sets the first day of the period.
    /// </summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the period.
    /// </summary>
    public DateOnly PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets the time zone the days are counted in.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the days of the period.
    /// </summary>
    public IList<TimeApprovalDay> Days { get; set; } = [];

    /// <summary>
    /// Gets or sets every minute of the period.
    /// </summary>
    public int TotalMinutes { get; set; }

    /// <summary>
    /// Gets or sets the billable minutes of the period.
    /// </summary>
    public int BillableMinutes { get; set; }

    /// <summary>
    /// Gets or sets whether the period can be submitted now.
    /// </summary>
    public bool CanSubmit { get; set; }

    /// <summary>
    /// Gets or sets whether the period can be recalled now.
    /// </summary>
    public bool CanRecall { get; set; }

    /// <summary>
    /// Gets or sets why it can't be submitted yet, such as time still running.
    /// </summary>
    public string SubmitHint { get; set; }
}

/// <summary>
/// A day of a period and its time.
/// </summary>
public sealed class TimeApprovalDay
{
    /// <summary>
    /// Gets or sets the day.
    /// </summary>
    public DateOnly Date { get; set; }

    /// <summary>
    /// Gets or sets the day's time, earliest first.
    /// </summary>
    public IList<TimeApprovalEntryRow> Entries { get; set; } = [];

    /// <summary>
    /// Gets or sets the day's minutes.
    /// </summary>
    public int Minutes { get; set; }
}

/// <summary>
/// An entry of a period, as people see it.
/// </summary>
public sealed class TimeApprovalEntryRow
{
    /// <summary>
    /// Gets or sets the entry.
    /// </summary>
    public TimeEntry Entry { get; set; }

    /// <summary>
    /// Gets or sets the stage's name.
    /// </summary>
    public string StageName { get; set; }

    /// <summary>
    /// Gets or sets the stage's color.
    /// </summary>
    public string StageColor { get; set; }

    /// <summary>
    /// Gets or sets whether the stage is billed.
    /// </summary>
    public bool Billable { get; set; }

    /// <summary>
    /// Gets or sets the start, in the period's time zone.
    /// </summary>
    public DateTime Start { get; set; }

    /// <summary>
    /// Gets or sets the end, in the period's time zone, or <see langword="null"/> while it runs.
    /// </summary>
    public DateTime? End { get; set; }

    /// <summary>
    /// Gets or sets the minutes.
    /// </summary>
    public int Minutes { get; set; }
}

/// <summary>
/// The cards of a time approval's page.
/// </summary>
public class TimeApprovalDetailViewModel
{
    /// <summary>
    /// Gets or sets the approval.
    /// </summary>
    public TimeApproval Approval { get; set; }

    /// <summary>
    /// Gets or sets the days of its period.
    /// </summary>
    public IList<TimeApprovalDay> Days { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was submitted, in the viewer's time.
    /// </summary>
    public DateTime? SubmittedLocal { get; set; }

    /// <summary>
    /// Gets or sets when it was decided, in the viewer's time.
    /// </summary>
    public DateTime? DecidedLocal { get; set; }

    /// <summary>
    /// Gets or sets when it was posted, in the viewer's time.
    /// </summary>
    public DateTime? PostedLocal { get; set; }

    /// <summary>
    /// Gets or sets its history, with each time in the viewer's time.
    /// </summary>
    public IList<(TimeApprovalChange Change, DateTime Local)> History { get; set; } = [];
}
