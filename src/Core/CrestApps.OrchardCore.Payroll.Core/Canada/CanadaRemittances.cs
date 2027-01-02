using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Core.Canada;
using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Works out a remittance's figures from the statements of its period, the same tax lines the liabilities add up.
/// </summary>
public static class CanadaRemittances
{
    private const string EmployerEnding = "-ER";

    private static readonly Dictionary<string, string> _lines = new(StringComparer.OrdinalIgnoreCase)
    {
        [CanadaIncomeTax.TaxCodes.Cpp] = CanadaRemittanceLines.Pension,
        [CanadaIncomeTax.TaxCodes.Cpp2] = CanadaRemittanceLines.Pension,
        [CanadaIncomeTax.TaxCodes.Qpp] = CanadaRemittanceLines.Pension,
        [CanadaIncomeTax.TaxCodes.Qpp2] = CanadaRemittanceLines.Pension,
        [CanadaIncomeTax.TaxCodes.EmploymentInsurance] = CanadaRemittanceLines.EmploymentInsurance,
        [CanadaIncomeTax.TaxCodes.EmploymentInsuranceQuebec] = CanadaRemittanceLines.EmploymentInsurance,
        [CanadaIncomeTax.TaxCodes.Qpip] = CanadaRemittanceLines.ParentalInsurance,
        [CanadaIncomeTax.TaxCodes.HealthServicesFund] = CanadaRemittanceLines.HealthServicesFund,
    };

    private static readonly string[] _order =
    [
        CanadaRemittanceLines.Pension,
        CanadaRemittanceLines.EmploymentInsurance,
        CanadaRemittanceLines.ParentalInsurance,
        CanadaRemittanceLines.HealthServicesFund,
        CanadaRemittanceLines.IncomeTax,
        CanadaRemittanceLines.Other,
    ];

    /// <summary>
    /// Gets whether an agency has a remittance statement here: the CRA, or Revenu Québec for the source deductions.
    /// </summary>
    /// <param name="period">The liability period.</param>
    /// <returns>Whether it has.</returns>
    public static bool Has(TaxLiabilityPeriod period)
        => period is not null
            && period.Group == TaxLiabilityGroups.Withholding
            && string.IsNullOrEmpty(period.Agency)
            && period.Jurisdiction is CanadaTaxAgencies.Federal or CanadaTaxAgencies.Quebec;

    /// <summary>
    /// Works out the figures.
    /// </summary>
    /// <param name="jurisdiction">The agency's jurisdiction, CA or CA-QC.</param>
    /// <param name="statements">The statements of the period, by the day their taxes belong to.</param>
    /// <param name="levies">The tax codes of the employer levies, which aren't part of it (<see cref="CanadaLevies.TaxCodes"/>).</param>
    /// <returns>The figures.</returns>
    public static CanadaRemittance Of(string jurisdiction, IEnumerable<PayStatement> statements, IReadOnlySet<string> levies)
    {
        ArgumentException.ThrowIfNullOrEmpty(jurisdiction);
        ArgumentNullException.ThrowIfNull(statements);
        ArgumentNullException.ThrowIfNull(levies);

        var amounts = new Dictionary<string, (decimal Employees, decimal Employer)>(StringComparer.Ordinal);
        var gross = 0m;
        var paid = new List<(DateOnly Day, string Person, decimal Gross)>();

        foreach (var statement in statements)
        {
            var lines = statement.Lines
                .Where(line => line.Type == PayLineType.Tax
                    && !levies.Contains(line.TaxCode ?? string.Empty)
                    && string.Equals(string.IsNullOrEmpty(line.RemittedTo) ? line.Jurisdiction : line.RemittedTo, jurisdiction, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (lines.Count == 0)
            {
                continue;
            }

            gross += statement.Gross;
            paid.Add((statement.PayDate, statement.StaffMemberId ?? statement.ProfileId, statement.Gross));

            foreach (var line in lines)
            {
                var name = LineOf(line);
                var (employees, employer) = amounts.GetValueOrDefault(name);

                amounts[name] = line.Payer == PayLinePayer.Employer ? (employees, employer + line.Amount) : (employees + line.Amount, employer);
            }
        }

        // A voided pay is there twice, once below zero: its person wasn't paid.
        DateOnly? last = paid.Count == 0 ? null : paid.Max(entry => entry.Day);
        var employeesPaid = paid.Where(entry => entry.Day == last).GroupBy(entry => entry.Person, StringComparer.Ordinal).Count(person => person.Sum(entry => entry.Gross) > 0);

        return new CanadaRemittance(
            [.. _order.Where(amounts.ContainsKey).Select(name => new CanadaRemittanceLine(name, amounts[name].Employees, amounts[name].Employer)).Where(line => line.Employees != 0 || line.Employer != 0)],
            gross,
            last,
            employeesPaid);
    }

    // The employer's share has its own code, the employee's with an ending.
    private static string LineOf(PayStatementLine line)
    {
        if (_lines.TryGetValue(line.TaxCode ?? string.Empty, out var name)
            || (line.TaxCode?.EndsWith(EmployerEnding, StringComparison.OrdinalIgnoreCase) == true && _lines.TryGetValue(line.TaxCode[..^EmployerEnding.Length], out name)))
        {
            return name;
        }

        return line.Payer == PayLinePayer.Employer || line.TaxCategory is not (null or IncomeTaxCategories.IncomeTax) ? CanadaRemittanceLines.Other : CanadaRemittanceLines.IncomeTax;
    }
}
