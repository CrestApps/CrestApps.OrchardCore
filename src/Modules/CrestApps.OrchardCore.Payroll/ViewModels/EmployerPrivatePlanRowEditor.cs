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
/// One row of the private plans, as its partial draws it.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record EmployerPrivatePlanRowEditor(string Prefix, string Key, EmployerPrivatePlanRow Row, EmployerViewModel Editor);
