using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stamps the agencies payroll taxes are paid to and checks them: one agency for a jurisdiction's taxes of a group, one
/// that takes a tax code, and schedules whose due dates are days.
/// </summary>
public sealed partial class TaxAgencyHandler : CatalogEntryHandlerBase<TaxAgency>
{
    private readonly IClock _clock;
    private readonly TaxAgencyStore _store;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxAgencyHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="store">The store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxAgencyHandler(IClock clock, TaxAgencyStore store, IStringLocalizer<TaxAgencyHandler> stringLocalizer)
    {
        _clock = clock;
        _store = store;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<TaxAgency> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Normalize(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<TaxAgency> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<TaxAgency> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Normalize(context.Model);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<TaxAgency> context, CancellationToken cancellationToken = default)
    {
        var agency = context.Model;

        Normalize(agency);

        if (string.IsNullOrEmpty(agency.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(TaxAgency.Name)]));
        }

        if (!Place().IsMatch(agency.Jurisdiction ?? string.Empty))
        {
            context.Result.Fail(new ValidationResult(S["Enter the jurisdiction, such as US, US-CA or CA-ON."], [nameof(TaxAgency.Jurisdiction)]));
        }

        if (agency.EmployerLevy && agency.Code is null)
        {
            context.Result.Fail(new ValidationResult(S["Enter the code of the employer levy, which is its tax code."], [nameof(TaxAgency.Code)]));
        }

        if (agency.NextDayFrom <= 0 || agency.WithReturnBelow < 0 || agency.CarriedUpTo < 0)
        {
            context.Result.Fail(new ValidationResult(S["The amounts can't be below zero."], [nameof(TaxAgency.NextDayFrom)]));
        }

        if (agency.Lookback is { } lookback && (lookback.Bands.Count == 0
            || lookback.Bands[^1].UpTo is not null
            || lookback.Bands.SkipLast(1).Any(band => band.UpTo is null)
            || lookback.Bands.SkipLast(1).Zip(lookback.Bands.SkipLast(1).Skip(1)).Any(pair => pair.First.UpTo >= pair.Second.UpTo)
            || lookback.Bands.Any(band => string.IsNullOrEmpty(band.Schedule))))
        {
            context.Result.Fail(new ValidationResult(S["The amounts of the lookback go up, and the last schedule has none: it is for anything more."], [nameof(TaxAgency.Lookback)]));
        }

        foreach (var (schedule, rule) in agency.Schedules)
        {
            if (rule.PartEnds.Any(day => day is < 1 or > 30) || rule.PartEnds.Zip(rule.PartEnds.Skip(1)).Any(pair => pair.First >= pair.Second))
            {
                context.Result.Fail(new ValidationResult(S["The days the parts of a month end on go up, from 1 to 30 ({0}).", schedule], [nameof(TaxAgency.Schedules)]));
            }

            if (rule.Due.Append(rule.QuarterEndDue).Append(rule.YearEndDue).Any(due => due is not null && !IsDay(due)))
            {
                context.Result.Fail(new ValidationResult(S["A due date is a day of a month, its last day, or a number of days or working days after the period ({0}).", schedule], [nameof(TaxAgency.Schedules)]));
            }
        }

        foreach (var other in (await _store.GetAllAsync(cancellationToken)).Where(other => other.ItemId != agency.ItemId))
        {
            if (string.Equals(other.Jurisdiction, agency.Jurisdiction, StringComparison.OrdinalIgnoreCase)
                && other.Group == agency.Group
                && string.Equals(other.Code, agency.Code, StringComparison.OrdinalIgnoreCase))
            {
                context.Result.Fail(new ValidationResult(S["{0} already takes these taxes of {1}.", other.Name, agency.Jurisdiction], [nameof(TaxAgency.Jurisdiction)]));
            }
            else if (other.TaxCodes.Intersect(agency.TaxCodes, StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } code)
            {
                context.Result.Fail(new ValidationResult(S["{0} already takes the tax {1}.", other.Name, code], [nameof(TaxAgency.TaxCodes)]));
            }
        }
    }

    private static bool IsDay(TaxDepositDue due)
        => new[] { due.Day is >= 1 and <= 31, due.LastDay, due.Days is >= 0, due.WorkingDays is >= 0 }.Count(set => set) == 1 && due.Months is >= 0 and <= 12;

    private static void Normalize(TaxAgency agency)
    {
        agency.Name = agency.Name?.Trim();
        agency.Jurisdiction = agency.Jurisdiction?.Trim().ToUpperInvariant();
        agency.Code = string.IsNullOrWhiteSpace(agency.Code) ? null : agency.Code.Trim().ToUpperInvariant();
        agency.Group = string.IsNullOrWhiteSpace(agency.Group) ? TaxLiabilityGroups.Withholding : agency.Group.Trim();
        agency.Holidays = string.IsNullOrWhiteSpace(agency.Holidays) ? TaxHolidays.Weekends : agency.Holidays.Trim();
        agency.DefaultSchedule = string.IsNullOrWhiteSpace(agency.DefaultSchedule) ? null : agency.DefaultSchedule.Trim();
        agency.ScheduleAfterNextDay = string.IsNullOrWhiteSpace(agency.ScheduleAfterNextDay) ? null : agency.ScheduleAfterNextDay.Trim();
        agency.Schedules ??= new Dictionary<string, TaxDepositRule>(StringComparer.Ordinal);
        agency.TaxCodes = [.. (agency.TaxCodes ?? [])
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)];

        // A levy's tax is its own code.
        if (agency.EmployerLevy && agency.Code is not null && !agency.TaxCodes.Contains(agency.Code, StringComparer.Ordinal))
        {
            agency.TaxCodes.Add(agency.Code);
        }
    }

    [GeneratedRegex("^[A-Z]{2}(-[A-Z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex Place();
}
