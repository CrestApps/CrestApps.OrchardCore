using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stamps the legal holidays and checks that their rule gives a day.
/// </summary>
public sealed class TaxHolidayHandler : CatalogEntryHandlerBase<TaxHoliday>
{
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxHolidayHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxHolidayHandler(IClock clock, IStringLocalizer<TaxHolidayHandler> stringLocalizer)
    {
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<TaxHoliday> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<TaxHoliday> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<TaxHoliday> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task ValidatingAsync(ValidatingContext<TaxHoliday> context, CancellationToken cancellationToken = default)
    {
        var holiday = context.Model;

        holiday.Calendar = holiday.Calendar?.Trim();
        holiday.Name = holiday.Name?.Trim();

        if (!TaxHolidayDates.IsCalendar(holiday.Calendar))
        {
            context.Result.Fail(new ValidationResult(S["Enter the calendar the holiday is of, such as FederalTax. Weekends and Banking aren't calendars of this list."], [nameof(TaxHoliday.Calendar)]));
        }

        if (string.IsNullOrEmpty(holiday.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(TaxHoliday.Name)]));
        }

        if (holiday.Month is < 1 or > 12)
        {
            context.Result.Fail(new ValidationResult(S["Enter a month from 1 to 12."], [nameof(TaxHoliday.Month)]));
        }
        else if (holiday.Day is null == holiday.Weekday is null)
        {
            context.Result.Fail(new ValidationResult(S["Enter a day of the month or choose a weekday, not both."], [nameof(TaxHoliday.Day)]));
        }
        else if (holiday.Day is { } day && (day < 1 || day > DateTime.DaysInMonth(2000, holiday.Month)))
        {
            context.Result.Fail(new ValidationResult(S["The month has no day {0}.", day], [nameof(TaxHoliday.Day)]));
        }

        if (holiday.Weekday is not null && holiday.Week is null or < 1 or > TaxHolidayDates.LastWeek)
        {
            context.Result.Fail(new ValidationResult(S["Choose which weekday of the month it is."], [nameof(TaxHoliday.Week)]));
        }

        if (holiday.EveryYears is < 1 || (holiday.EveryYears > 1 && holiday.FirstYear is null))
        {
            context.Result.Fail(new ValidationResult(S["A holiday that isn't every year needs the year it is counted from."], [nameof(TaxHoliday.FirstYear)]));
        }

        if (holiday.LastYear < holiday.FirstYear)
        {
            context.Result.Fail(new ValidationResult(S["The last year can't be before the first year."], [nameof(TaxHoliday.LastYear)]));
        }

        return Task.CompletedTask;
    }
}
