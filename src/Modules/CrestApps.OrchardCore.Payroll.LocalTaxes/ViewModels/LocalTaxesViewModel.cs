using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.ViewModels;

/// <summary>
/// The page that suggests a person's local tax codes.
/// </summary>
public class LocalTaxesViewModel
{
    /// <summary>
    /// Gets or sets the day the codes chosen start.
    /// </summary>
    public DateOnly? EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the codes chosen, as <c>US-OH|WorkLocalCode|18000</c>.
    /// </summary>
    public string[] Codes { get; set; } = [];

    /// <summary>
    /// Gets or sets the pay profile.
    /// </summary>
    [BindNever]
    public string ProfileId { get; set; }

    /// <summary>
    /// Gets or sets the person's name.
    /// </summary>
    [BindNever]
    public string StaffName { get; set; }

    /// <summary>
    /// Gets or sets the addresses that are looked up.
    /// </summary>
    [BindNever]
    public LocalTaxAddresses Addresses { get; set; }

    /// <summary>
    /// Gets or sets what was found, or <see langword="null"/> before the lookup.
    /// </summary>
    [BindNever]
    public LocalTaxLookup Lookup { get; set; }
}
