using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The general card of the project editor.
/// </summary>
public class ProjectViewModel
{
    /// <summary>Gets or sets the number, shown once given.</summary>
    [BindNever]
    public string Number { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the project type.</summary>
    public string TypeId { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the account's name, for the selector.</summary>
    [BindNever]
    public string AccountName { get; set; }

    /// <summary>Gets or sets how the project is billed.</summary>
    public ProjectBillingMethod BillingMethod { get; set; }

    /// <summary>Gets or sets the currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets the currencies to choose from; <see langword="null"/> when there is no managed currency.</summary>
    [BindNever]
    public IReadOnlyList<SelectListItem> Currencies { get; set; }

    /// <summary>Gets or sets the agreement the work is charged to.</summary>
    public string AgreementId { get; set; }

    /// <summary>Gets or sets the health.</summary>
    public ProjectHealth Health { get; set; }

    /// <summary>Gets or sets why the health is what it is.</summary>
    public string HealthComment { get; set; }

    /// <summary>Gets or sets the types to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Types { get; set; } = [];
}
