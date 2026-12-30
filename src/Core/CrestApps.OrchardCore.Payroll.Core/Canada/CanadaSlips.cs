using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The kinds of a T4 or RL-1 slip, as the data sets give them.
/// </summary>
public static class CanadaSlipTypes
{
    /// <summary>A slip the agency has none of yet.</summary>
    public const string Original = "Original";

    /// <summary>A slip that replaces one filed before.</summary>
    public const string Amended = "Amended";

    /// <summary>A slip filed before that should not have been.</summary>
    public const string Cancelled = "Cancelled";

    /// <summary>A slip of an amended filing that is as it was filed: it isn't sent again.</summary>
    public const string Unchanged = "Unchanged";
}

/// <summary>
/// A slip of a filing with what it is to the agency.
/// </summary>
/// <param name="Type">The kind (<see cref="CanadaSlipTypes"/>).</param>
/// <param name="Slip">The slip to send: the correct one, or for a cancelled one the slip as it was filed.</param>
/// <param name="Before">The slip as it was filed, or <see langword="null"/> for an original.</param>
public sealed record CanadaSlip(string Type, PayrollFilingPerson Slip, PayrollFilingPerson Before);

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
            || !string.Equals(before.TaxIdHint, now.TaxIdHint, StringComparison.Ordinal)
            || before.Boxes.Keys.Union(now.Boxes.Keys, StringComparer.Ordinal).Any(box => before.Boxes.GetValueOrDefault(box) != now.Boxes.GetValueOrDefault(box));
}
