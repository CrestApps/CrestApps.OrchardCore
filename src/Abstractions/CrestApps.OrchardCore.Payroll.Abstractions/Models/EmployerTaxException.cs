using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Addresses.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// An employer's own record that a jurisdiction's taxes, or one of them, are calculated elsewhere until a day.
/// </summary>
public sealed class EmployerTaxException
{
    /// <summary>
    /// Gets or sets the jurisdiction, such as US-CA. It covers that jurisdiction only, not the ones in it.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the tax it covers, such as US-CA-SDI, or <see langword="null"/> for every tax of the jurisdiction.
    /// </summary>
    public string TaxCode { get; set; }

    /// <summary>
    /// Gets or sets why, such as the provider that calculates and pays the tax.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the last pay date it covers.
    /// </summary>
    public DateOnly LastDay { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who recorded it, or <see langword="null"/> for a recipe.
    /// </summary>
    public string RecordedBy { get; set; }

    /// <summary>
    /// Gets or sets when it was recorded.
    /// </summary>
    public DateTime? RecordedUtc { get; set; }

    /// <summary>
    /// Gets whether it covers a tax paid on a day.
    /// </summary>
    /// <param name="jurisdiction">The tax's jurisdiction.</param>
    /// <param name="taxCode">The tax code, or <see langword="null"/> for a jurisdiction's taxes together.</param>
    /// <param name="payDate">The pay date.</param>
    /// <returns>Whether it does.</returns>
    public bool Covers(string jurisdiction, string taxCode, DateOnly payDate)
        => payDate <= LastDay
            && !string.IsNullOrEmpty(jurisdiction)
            && string.Equals(Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)
            && (string.IsNullOrEmpty(TaxCode) || string.Equals(TaxCode, taxCode, StringComparison.OrdinalIgnoreCase));
}
