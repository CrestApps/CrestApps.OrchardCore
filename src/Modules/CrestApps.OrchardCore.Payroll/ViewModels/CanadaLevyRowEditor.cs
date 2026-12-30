using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// One row of the levies on the Canada card: what its fields are named and what it shows.
/// </summary>
/// <param name="Prefix">The name of the list.</param>
/// <param name="Key">The key of the row.</param>
/// <param name="Row">The figures.</param>
/// <param name="Taxes">The levies to choose from.</param>
public sealed record CanadaLevyRowEditor(string Prefix, string Key, CanadaLevyRow Row, IList<SelectListItem> Taxes);
