using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>A person of a state's W-2 file.</summary>
/// <param name="StaffMemberId">The staff member, to name them in a problem.</param>
/// <param name="Person">The person.</param>
/// <param name="Wages">The state wages (box 16).</param>
/// <param name="Tax">The state income tax (box 17).</param>
/// <param name="Taxes">The amounts of each tax the person paid the state, or <see langword="null"/> when they weren't kept.</param>
/// <param name="Localities">The local amounts of the state (boxes 18 to 20).</param>
public sealed record StateW2Person(string StaffMemberId, Efw2Person Person, decimal Wages, decimal Tax, IReadOnlyList<PayrollFilingTaxAmount> Taxes, IReadOnlyList<PayrollFilingJurisdictionAmount> Localities);
