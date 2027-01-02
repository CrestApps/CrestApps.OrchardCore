using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Until when a tax that wasn't withheld can be corrected in a later pay. The IRS (Publication 15, section 13) lets an
/// employer recover income tax and Additional Medicare Tax from the person only by the last day of the calendar year of
/// the pay; the other taxes have no such day.
/// </summary>
public static class PayTaxRecovery
{
    // Additional Medicare Tax is a contribution by its category, and follows income tax here.
    private const string AdditionalMedicareTaxCode = "US-MED-ADD";

    /// <summary>
    /// Gets whether a person's tax can be recorded in a later pay.
    /// </summary>
    /// <param name="taxCode">The tax's code.</param>
    /// <param name="taxCategory">The tax's category.</param>
    /// <param name="payDate">The pay date the tax is of.</param>
    /// <param name="on">The later pay date.</param>
    /// <returns>Whether it can.</returns>
    public static bool CanRecord(string taxCode, string taxCategory, DateOnly payDate, DateOnly on)
        => payDate.Year == on.Year
            || !(string.Equals(taxCategory, IncomeTaxCategories.IncomeTax, StringComparison.OrdinalIgnoreCase)
                || string.Equals(taxCode, AdditionalMedicareTaxCode, StringComparison.OrdinalIgnoreCase));
}
