namespace CrestApps.OrchardCore.TimeTracker;

/// <summary>
/// The constants of the Time Tracker module.
/// </summary>
public static class TimeTrackerConstants
{
    /// <summary>
    /// The YesSql collection time is kept in.
    /// </summary>
    public const string CollectionName = "TimeTracker";

    /// <summary>
    /// The name of the recipe step and deployment step.
    /// </summary>
    public const string RecipeStepName = "TimeTracker";

    /// <summary>
    /// The first part of the name of the lock taken on a person while their time changes.
    /// </summary>
    public const string UserLockPrefix = "TIMETRACKER_USER_";

    /// <summary>
    /// The first part of the name of the lock taken on a person's approval period while it changes.
    /// </summary>
    public const string ApprovalLockPrefix = "TIMETRACKER_APPROVAL_";

    /// <summary>
    /// The approval type of time approvals, an Approvals request's subject kind; it never changes.
    /// </summary>
    public const string ApprovalSubjectKind = "TimeApproval";

    /// <summary>
    /// The technical name of the approval policy time approvals are submitted under, seeded with the person's manager as
    /// approver.
    /// </summary>
    public const string ApprovalPolicyName = "TimeApproval";

    /// <summary>
    /// The name of the recipe step and deployment step of time approvals.
    /// </summary>
    public const string ApprovalsRecipeStepName = "TimeApprovals";

    /// <summary>
    /// The site settings group of time approval (<b>Settings &gt; Time Approval</b>).
    /// </summary>
    public const string ApprovalSettingsGroupId = "time-approval";

    /// <summary>
    /// The record kind of a time entry, for references to it such as a billable item's source.
    /// </summary>
    public const string EntryRecordKind = "TimeEntry";

    /// <summary>
    /// The feature identifiers.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Time Tracker.
        /// </summary>
        public const string TimeTracker = "CrestApps.OrchardCore.TimeTracker";

        /// <summary>
        /// Time Approval: approval of people's time per period, rate snapshots and billable items.
        /// </summary>
        public const string Approvals = "CrestApps.OrchardCore.TimeTracker.Approvals";
    }

    /// <summary>
    /// Where time entries come from.
    /// </summary>
    public static class Sources
    {
        /// <summary>
        /// The person, on their clock.
        /// </summary>
        public const string Self = "Self";

        /// <summary>
        /// A manager.
        /// </summary>
        public const string Manager = "Manager";

        /// <summary>
        /// A kiosk.
        /// </summary>
        public const string Kiosk = "Kiosk";

        /// <summary>
        /// A phone or tablet app.
        /// </summary>
        public const string Mobile = "Mobile";

        /// <summary>
        /// The Contact Center, from the agent's state.
        /// </summary>
        public const string ContactCenter = "ContactCenter";

        /// <summary>
        /// Approved time off.
        /// </summary>
        public const string TimeOff = "TimeOff";

        /// <summary>
        /// The API.
        /// </summary>
        public const string Api = "Api";

        /// <summary>
        /// A recipe or deployment import.
        /// </summary>
        public const string Import = "Import";

        /// <summary>
        /// Work on a help desk ticket; the source ref is the ticket's record (<c>Ticket:{id}</c>).
        /// </summary>
        public const string Ticket = "Ticket";

        /// <summary>
        /// Labor on a work order; the source ref is the work order's record (<c>WorkOrder:{id}</c>). Work Orders bills its
        /// labor itself, so time approval never posts it.
        /// </summary>
        public const string WorkOrder = "WorkOrder";
    }
}
