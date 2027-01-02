using Microsoft.AspNetCore.Mvc.Rendering;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;

/// <summary>
/// The form of <b>Settings &gt; Time Approval</b>.
/// </summary>
public class TimeApprovalSettingsViewModel
{
    /// <summary>
    /// Gets or sets the pay code approved time is paid under; empty for no pay inputs.
    /// </summary>
    public string PayCodeId { get; set; }

    /// <summary>
    /// Gets or sets the pay codes to choose from.
    /// </summary>
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public IList<SelectListItem> PayCodes { get; set; } = [];
}
