using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// One usage charge row of the plan's editor, drawn for a saved charge and for the repeater's template.
/// </summary>
/// <param name="Key">The row's key in the posted list.</param>
/// <param name="Number">The charge's number on the page, from 1; 0 for a new charge.</param>
/// <param name="Charge">The charge.</param>
/// <param name="Meters">The meters a charge can bill.</param>
/// <param name="TierToken">The key a new tier row's template carries: the repeater's own for a saved charge, another for
/// the template of a new charge, which the page turns into the repeater's once the charge is added.</param>
public sealed record RecurringUsageChargeRow(string Key, int Number, RecurringUsageChargeEditViewModel Charge, IReadOnlyList<SelectListItem> Meters, string TierToken);
