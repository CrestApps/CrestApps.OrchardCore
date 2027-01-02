using CrestApps.OrchardCore.Approvals.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Approvals.ViewModels;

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
