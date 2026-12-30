using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Core.Services;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Taxation.Services;

/// <summary>
/// Reads which of the payroll taxes the country packs expect the site has rules for.
/// </summary>
public sealed class PayrollTaxCoverageReader
{
    private readonly IIncomeTaxRuleManager _rules;
    private readonly IncomeTaxCoverageOptions _coverage;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollTaxCoverageReader"/> class.
    /// </summary>
    /// <param name="rules">The income tax rules.</param>
    /// <param name="coverage">The taxes the country packs expect.</param>
    public PayrollTaxCoverageReader(IIncomeTaxRuleManager rules, IOptions<IncomeTaxCoverageOptions> coverage)
    {
        _rules = rules;
        _coverage = coverage.Value;
    }

    /// <summary>
    /// Reads a year.
    /// </summary>
    /// <param name="year">The year.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What each jurisdiction has and lacks.</returns>
    public async Task<IReadOnlyList<PayrollTaxCoverage>> ReadAsync(int year, CancellationToken cancellationToken = default)
        => PayrollTaxCoverageReport.Create(_coverage.Taxes, await _rules.ListAsync(cancellationToken), year);
}
