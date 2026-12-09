using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Services;

internal static class PayPreview
{
    public static async Task<PayCalculationContext> CalculateAsync(
        EmployeePayProfile profile,
        PaySchedule schedule,
        DateOnly day,
        PayCalculationContextFactory contexts,
        IPayCalculator calculator,
        CancellationToken cancellationToken)
    {
        var (start, end) = schedule.PeriodOn(day);
        var context = await contexts.CreateAsync(profile, new PayCalculationRequest
        {
            PeriodStart = start,
            PeriodEnd = end,
            PayDate = schedule.PayDateFor(end),
        }, cancellationToken);

        await calculator.CalculateAsync(context, cancellationToken);

        return context;
    }
}
