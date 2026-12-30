using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A yearly value of a form that a filing took from an earlier year.
/// </summary>
/// <param name="Name">The value's name, such as MaximumPensionableEarnings.</param>
/// <param name="Year">The year it was set for.</param>
/// <param name="Amount">The value.</param>
public sealed record PayrollFilingOldValue(string Name, int Year, decimal Amount);
