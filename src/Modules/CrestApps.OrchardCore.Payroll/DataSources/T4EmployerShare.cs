using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// What an employer owes for one T4 slip: its Canada Pension Plan contributions and Employment Insurance premiums.
/// </summary>
/// <param name="Cpp">The Canada Pension Plan contributions.</param>
/// <param name="Cpp2">The second additional contributions.</param>
/// <param name="Ei">The Employment Insurance premiums.</param>
public readonly record struct T4EmployerShare(decimal Cpp, decimal Cpp2, decimal Ei)
{
    /// <summary>
    /// Splits the employer's amounts of a T4 filing (27, 27A and 19) among its slips, by what each person paid (16, 16A
    /// and 18), so that the parts add up to the filing's.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <returns>The part of each slip.</returns>
    public static Dictionary<PayrollFilingPerson, T4EmployerShare> Of(PayrollFiling filing)
    {
        var cpp = Split(filing, "27", "16");
        var cpp2 = Split(filing, "27A", "16A");
        var ei = Split(filing, "19", "18");

        var shares = new Dictionary<PayrollFilingPerson, T4EmployerShare>(ReferenceEqualityComparer.Instance);

        for (var i = 0; i < filing.People.Count; i++)
        {
            shares[filing.People[i]] = new T4EmployerShare(cpp[i], cpp2[i], ei[i]);
        }

        return shares;
    }

    // Each part is the rounded running total less the one before it, so no cent is lost.
    private static decimal[] Split(PayrollFiling filing, string employerBox, string employeeBox)
    {
        var total = filing.Boxes.GetValueOrDefault(employerBox);
        var paid = filing.People.Sum(person => person.Boxes.GetValueOrDefault(employeeBox));
        var parts = new decimal[filing.People.Count];
        var running = 0m;
        var given = 0m;

        for (var i = 0; i < parts.Length && paid != 0; i++)
        {
            running += filing.People[i].Boxes.GetValueOrDefault(employeeBox);

            var upTo = Math.Round(total * running / paid, 2, MidpointRounding.AwayFromZero);

            parts[i] = upTo - given;
            given = upTo;
        }

        return parts;
    }
}
