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
/// The fields of a certificate, as their partial draws them.
/// </summary>
/// <param name="Prefix">The model-binding name of the values.</param>
/// <param name="Fields">The fields.</param>
/// <param name="Values">The typed values.</param>
public sealed record PayProfileElectionFieldsEditor(string Prefix, IEnumerable<CrestApps.OrchardCore.Taxation.Services.ElectionField> Fields, IDictionary<string, string> Values);
