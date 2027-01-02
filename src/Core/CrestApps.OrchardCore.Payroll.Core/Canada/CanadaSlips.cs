using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Compares the slips of an amended filing with those of the filing it corrects.
/// </summary>
public static class CanadaSlips
{
    /// <summary>
    /// Lists the slips of a filing: all of them originals, or for an amendment what became of each slip, those cancelled
    /// last.
    /// </summary>
    /// <param name="filing">The filing.</param>
    /// <param name="corrected">The filing it corrects, or <see langword="null"/> for a first one.</param>
    /// <returns>The slips.</returns>
    public static IReadOnlyList<CanadaSlip> List(PayrollFiling filing, PayrollFiling corrected)
    {
        ArgumentNullException.ThrowIfNull(filing);

        if (corrected is null)
        {
            return [.. filing.People.Select(slip => new CanadaSlip(CanadaSlipTypes.Original, slip, null))];
        }

        var left = corrected.People.ToList();
        var slips = new List<CanadaSlip>();

        foreach (var slip in filing.People)
        {
            // A person has a slip for each province of employment.
            var before = left.Find(candidate => IsSameSlip(candidate, slip));

            if (before is null)
            {
                slips.Add(new CanadaSlip(CanadaSlipTypes.Original, slip, null));

                continue;
            }

            left.Remove(before);
            slips.Add(new CanadaSlip(Differs(before, slip) ? CanadaSlipTypes.Amended : CanadaSlipTypes.Unchanged, slip, before));
        }

        slips.AddRange(left.Select(slip => new CanadaSlip(CanadaSlipTypes.Cancelled, slip, slip)));

        return slips;
    }

    private static bool IsSameSlip(PayrollFilingPerson one, PayrollFilingPerson other)
        => string.Equals(one.ProfileId, other.ProfileId, StringComparison.Ordinal)
            && string.Equals(one.StaffMemberId, other.StaffMemberId, StringComparison.Ordinal)
            && string.Equals(one.Jurisdiction ?? string.Empty, other.Jurisdiction ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    private static bool Differs(PayrollFilingPerson before, PayrollFilingPerson now)
        => !string.Equals(before.Name?.Trim(), now.Name?.Trim(), StringComparison.Ordinal)
            || !PayrollFilingTaxIds.AreSame(before, now)
            || before.Boxes.Keys.Union(now.Boxes.Keys, StringComparer.Ordinal).Any(box => before.Boxes.GetValueOrDefault(box) != now.Boxes.GetValueOrDefault(box))
            || (before.Codes ?? []).Keys.Union((now.Codes ?? []).Keys, StringComparer.Ordinal).Any(box => !string.Equals(before.Codes?.GetValueOrDefault(box) ?? string.Empty, now.Codes?.GetValueOrDefault(box) ?? string.Empty, StringComparison.Ordinal));
}
