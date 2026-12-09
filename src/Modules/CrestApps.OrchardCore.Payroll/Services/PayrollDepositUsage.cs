using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

internal static class PayrollDepositUsage
{
    // A filed annual return covers every quarter of its year.
    public static async Task<bool> IsFiledAsync(IPayrollFilingManager filings, TaxDeposit deposit, CancellationToken cancellationToken)
    {
        var quarter = ((deposit.PeriodEnd.Month - 1) / 3) + 1;

        return (await filings.ListByEmployersAsync([deposit.EmployerId], cancellationToken))
            .Any(filing => filing.Status != PayrollFilingStatus.Draft && filing.Year == deposit.PeriodEnd.Year && (filing.Quarter == 0 || filing.Quarter == quarter));
    }
}
