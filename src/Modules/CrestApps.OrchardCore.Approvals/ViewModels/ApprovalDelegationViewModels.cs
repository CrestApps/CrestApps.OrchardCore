using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Approvals.ViewModels;

/// <summary>
/// The editor of an approval delegation.
/// </summary>
public class ApprovalDelegationViewModel
{
    /// <summary>
    /// Gets or sets whose approvals are handed over.
    /// </summary>
    public string DelegatorUserId { get; set; }

    /// <summary>
    /// Gets or sets who decides in their place.
    /// </summary>
    public string DelegateUserId { get; set; }

    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public DateOnly? StartsOn { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public DateOnly? EndsOn { get; set; }

    /// <summary>
    /// Gets or sets the approval types handed over; empty for every type.
    /// </summary>
    public string[] Types { get; set; } = [];

    /// <summary>
    /// Gets or sets the note.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the approval types to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> TypeOptions { get; set; } = [];
}

/// <summary>
/// The policy simulation page: what would be asked, and who would decide.
/// </summary>
public class ApprovalSimulationViewModel
{
    /// <summary>
    /// Gets or sets the approval type.
    /// </summary>
    public string SubjectKind { get; set; }

    /// <summary>
    /// Gets or sets the policy, by id or technical name; empty for the one the rules choose.
    /// </summary>
    public string Policy { get; set; }

    /// <summary>
    /// Gets or sets the amount.
    /// </summary>
    public decimal? Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the access scope.
    /// </summary>
    public string AccessScope { get; set; }

    /// <summary>
    /// Gets or sets the staff member the request would be about.
    /// </summary>
    public string SubjectStaffMemberId { get; set; }

    /// <summary>
    /// Gets or sets who would ask; empty for the signed-in person.
    /// </summary>
    public string RequesterUserId { get; set; }

    /// <summary>
    /// Gets or sets the approval types to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> TypeOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the policies to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> PolicyOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the managed currencies to choose from, or null to type the code, without Products or managed currencies.
    /// </summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Currencies { get; set; }

    /// <summary>
    /// Gets or sets the result, once simulated.
    /// </summary>
    [BindNever]
    public ApprovalSimulation Result { get; set; }

    /// <summary>
    /// Gets or sets the names of the users the result names, by id.
    /// </summary>
    [BindNever]
    public IDictionary<string, string> UserNames { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>
/// The page a decision link opens: what is decided, and a button to confirm.
/// </summary>
public class ApprovalDecisionLinkViewModel
{
    /// <summary>
    /// Gets or sets the link's token.
    /// </summary>
    public string Token { get; set; }

    /// <summary>
    /// Gets or sets the note; a rejection needs one.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the decision the link makes.
    /// </summary>
    [BindNever]
    public ApprovalDecisionKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the request.
    /// </summary>
    [BindNever]
    public ApprovalRequest Request { get; set; }

    /// <summary>
    /// Gets or sets why the link can't decide, or the decision's outcome.
    /// </summary>
    [BindNever]
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets whether the link decided the request.
    /// </summary>
    [BindNever]
    public bool Decided { get; set; }

    /// <summary>
    /// Gets or sets the request's page in the admin.
    /// </summary>
    [BindNever]
    public string RequestUrl { get; set; }
}

/// <summary>
/// The editor of the Approvals settings.
/// </summary>
public class ApprovalsSettingsViewModel
{
    /// <summary>
    /// Gets or sets whether the notices that ask for a decision carry Approve and Reject links.
    /// </summary>
    public bool SendDecisionLinks { get; set; }

    /// <summary>
    /// Gets or sets how many hours a decision link works.
    /// </summary>
    public int DecisionLinkHours { get; set; }
}
