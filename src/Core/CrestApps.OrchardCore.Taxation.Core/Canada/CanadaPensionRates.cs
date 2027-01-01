using CrestApps.OrchardCore.Taxation.Services;

namespace CrestApps.OrchardCore.Taxation.Core.Canada;

/// <summary>
/// Which CPP and QPP rates the withholding formulas need. They are figures of a year, so they come from the rule and
/// never from code: a rule without one it needs is not calculated.
/// </summary>
internal static class CanadaPensionRates
{
    /// <summary>
    /// Gets the pension rates a payment needs: the plan of where the person works, and the other plan's when they paid into
    /// it earlier in the year.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The parameter keys.</returns>
    public static IEnumerable<string> Required(IncomeTaxRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        string[] canada = [CanadaIncomeTax.Parameters.CppRate, CanadaIncomeTax.Parameters.CppBaseRate];
        string[] quebec = [CanadaIncomeTax.Parameters.QppRate, CanadaIncomeTax.Parameters.QppBaseRate];
        var worksInQuebec = CanadaPay.WorksInQuebec(request);
        var paidIntoOther = request.ToDate(worksInQuebec ? CanadaIncomeTax.TaxCodes.Cpp : CanadaIncomeTax.TaxCodes.Qpp).YearTax > 0;

        return paidIntoOther ? canada.Concat(quebec) : worksInQuebec ? quebec : canada;
    }
}
