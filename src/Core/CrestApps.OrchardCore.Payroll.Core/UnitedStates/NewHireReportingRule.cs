using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Staff.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// How many days a state gives to report a new hire.
/// </summary>
/// <param name="Jurisdiction">The state, such as US-CA.</param>
/// <param name="Days">The calendar days from the hire.</param>
/// <param name="Source">The official document, by its id in the register of tax sources.</param>
/// <param name="SourcePage">Where it says so.</param>
public sealed record NewHireReportingRule(string Jurisdiction, int Days, string Source, string SourcePage = null);
