using System.Globalization;
using System.Text;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>A contractor's Form 1099-NEC of the IRIS file.</summary>
/// <param name="Year">The tax year.</param>
/// <param name="PayerName">The payer's legal name.</param>
/// <param name="PayerEin">The payer's employer identification number.</param>
/// <param name="PayerPhone">The payer's phone, or <see langword="null"/>.</param>
/// <param name="PayerAddress">The payer's address.</param>
/// <param name="StaffMemberId">The contractor's staff member, to name them in a problem.</param>
/// <param name="Name">The contractor's name.</param>
/// <param name="TaxId">The contractor's tax id, with its dashes.</param>
/// <param name="Address">The contractor's address.</param>
/// <param name="Compensation">The nonemployee compensation.</param>
/// <param name="Withheld">The federal income tax withheld.</param>
/// <param name="Corrects">Whether the form corrects one already filed.</param>
public sealed record IrisContractor(
    int Year,
    string PayerName,
    string PayerEin,
    string PayerPhone,
    IrisAddress PayerAddress,
    string StaffMemberId,
    string Name,
    string TaxId,
    IrisAddress Address,
    decimal Compensation,
    decimal Withheld,
    bool Corrects);
