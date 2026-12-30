using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.TaxForms;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// A row of Schedule A (Form 940).
/// </summary>
/// <param name="State">The state's two letters.</param>
/// <param name="Wages">The FUTA taxable wages.</param>
/// <param name="Rate">The reduction rate, or zero.</param>
/// <param name="Amount">The credit reduction.</param>
public sealed record FutaCreditReduction(string State, decimal Wages, decimal Rate, decimal Amount);
