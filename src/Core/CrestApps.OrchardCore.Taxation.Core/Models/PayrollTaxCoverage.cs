using CrestApps.OrchardCore.Taxation.Models;

namespace CrestApps.OrchardCore.Taxation.Core.Models;

/// <summary>
/// The payroll taxes of a jurisdiction in a year: what the country packs expect it to have, and what the site has rules for.
/// </summary>
public sealed class PayrollTaxCoverage
{
    /// <summary>Gets or sets the jurisdiction, such as US or US-MI.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the year.</summary>
    public int Year { get; set; }

    /// <summary>Gets or sets the taxes, by code.</summary>
    public IReadOnlyList<PayrollTaxCoverageLine> Taxes { get; set; } = [];

    /// <summary>
    /// Gets whether a pay run of the year can stop for want of a rule: a tax everyone owes has no rule for a part of it.
    /// </summary>
    public bool IsIncomplete
        => Taxes.Any(tax => !tax.IsOptional && tax.MissingFrom is not null);
}
