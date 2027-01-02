using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.TaxForms;

/// <summary>
/// Compares the tax ids of people on a filing and on the one it corrects.
/// </summary>
public static class PayrollFilingTaxIds
{
    /// <summary>
    /// Gets whether two statements have the same tax id: by the hash of the whole number, or by its last characters for a
    /// filing prepared before the hash was kept.
    /// </summary>
    /// <param name="one">A person's statement.</param>
    /// <param name="other">Another one.</param>
    /// <returns>Whether they are the same.</returns>
    public static bool AreSame(PayrollFilingPerson one, PayrollFilingPerson other)
    {
        ArgumentNullException.ThrowIfNull(one);
        ArgumentNullException.ThrowIfNull(other);

        // The hash is of the number alone; the last characters are as they were typed, spaces included.
        return string.IsNullOrEmpty(one.TaxIdHash) || string.IsNullOrEmpty(other.TaxIdHash)
            ? string.Equals(one.TaxIdHint, other.TaxIdHint, StringComparison.Ordinal)
            : string.Equals(one.TaxIdHash, other.TaxIdHash, StringComparison.Ordinal);
    }
}
