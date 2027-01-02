using CrestApps.OrchardCore.Payroll.Core.Calculation;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Works out what a person would be paid for a period of their pay schedule, without keeping anything.
/// </summary>
public sealed class PayPreviewService
{
    private readonly IPayScheduleManager _schedules;
    private readonly PayCalculationContextFactory _contexts;
    private readonly IPayCalculator _calculator;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayPreviewService"/> class.
    /// </summary>
    /// <param name="schedules">The pay schedules.</param>
    /// <param name="contexts">The factory of pay calculations.</param>
    /// <param name="calculator">The pay calculator.</param>
    /// <param name="localClock">The local clock.</param>
    public PayPreviewService(
        IPayScheduleManager schedules,
        PayCalculationContextFactory contexts,
        IPayCalculator calculator,
        ILocalClock localClock)
    {
        _schedules = schedules;
        _contexts = contexts;
        _calculator = calculator;
        _localClock = localClock;
    }

    /// <summary>
    /// Calculates the pay of a profile for the period that holds a day.
    /// </summary>
    /// <param name="profile">The pay profile.</param>
    /// <param name="on">A day of the period, or <see langword="null"/> for today.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The calculated pay, or <see langword="null"/> when the profile is on no pay schedule.</returns>
    public async Task<PayCalculationContext> PreviewAsync(EmployeePayProfile profile, DateOnly? on, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (string.IsNullOrEmpty(profile.PayScheduleId) || await _schedules.FindByIdAsync(profile.PayScheduleId, cancellationToken) is not { } schedule)
        {
            return null;
        }

        var day = on ?? DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var (start, end) = schedule.PeriodOn(day);
        var context = await _contexts.CreateAsync(profile, new PayCalculationRequest
        {
            PeriodStart = start,
            PeriodEnd = end,
            PayDate = schedule.PayDateFor(end),
        }, cancellationToken);

        await _calculator.CalculateAsync(context, cancellationToken);

        return context;
    }
}
