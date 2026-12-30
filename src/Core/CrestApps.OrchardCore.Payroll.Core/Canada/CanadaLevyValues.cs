using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// Gives each levy's accrual rate to the taxes of a pay. A year with no figures gives none, so the pay stops until they
/// are entered.
/// </summary>
public sealed class CanadaLevyValues : IEmployerTaxValueProvider
{
    /// <inheritdoc />
    public IEnumerable<IncomeTaxPayerValue> List(Employer employer, DateOnly day)
        => (employer.GetCanadaSettings().Levies ?? [])
            .Where(levy => levy.Year == day.Year && !string.IsNullOrEmpty(levy.TaxCode))
            .Select(levy => new IncomeTaxPayerValue { TaxCode = levy.TaxCode, Value = CanadaLevies.AccrualRate(levy) });
}
