using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Approvals.ViewModels;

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
