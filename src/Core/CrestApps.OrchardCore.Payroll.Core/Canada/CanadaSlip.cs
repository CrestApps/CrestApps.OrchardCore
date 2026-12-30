using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// A slip of a filing with what it is to the agency.
/// </summary>
/// <param name="Type">The kind (<see cref="CanadaSlipTypes"/>).</param>
/// <param name="Slip">The slip to send: the correct one, or for a cancelled one the slip as it was filed.</param>
/// <param name="Before">The slip as it was filed, or <see langword="null"/> for an original.</param>
public sealed record CanadaSlip(string Type, PayrollFilingPerson Slip, PayrollFilingPerson Before);
