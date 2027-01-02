using CrestApps.Core;
using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// Resolves the rates of work from the active rate cards (<see cref="RateCalculator"/>, walking the scopes registered with
/// <c>AddRateScope</c> in their order), Exchange Rates' rates of the
/// work date, the stage's Billable category and the staff member's cost of an hour (<see cref="StaffPayRates.CostOn"/>).
/// </summary>
internal sealed class RateResolver : IRateResolver
{
    private readonly RateCardStore _cards;
    private readonly IExchangeRateService _exchangeRates;
    private readonly ITimeStageManager _stages;
    private readonly ITimeCategoryManager _categories;
    private readonly IStaffMemberManager _staff;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly RateScopeOptions _scopes;

    public RateResolver(
        RateCardStore cards,
        IExchangeRateService exchangeRates,
        ITimeStageManager stages,
        ITimeCategoryManager categories,
        IStaffMemberManager staff,
        ILocalClock localClock,
        IClock clock,
        IOptions<RateScopeOptions> scopes)
    {
        _scopes = scopes.Value;
        _cards = cards;
        _exchangeRates = exchangeRates;
        _stages = stages;
        _categories = categories;
        _staff = staff;
        _localClock = localClock;
        _clock = clock;
    }

    public async Task<RateResolution> ResolveAsync(RateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var date = request.Date ?? await GetWorkDateAsync(request);
        var billable = request.StageBillable ?? await IsBillableAsync(request.TimeStageId, cancellationToken);
        var staff = string.IsNullOrEmpty(request.StaffMemberId) ? null : await _staff.FindByIdAsync(request.StaffMemberId, cancellationToken);

        // Work that names no role is priced as the person's default work role.
        var roleId = request.WorkRoleId;

        if (string.IsNullOrEmpty(roleId) && staff is not null && staff.TryGet<StaffWorkRole>(out var staffRole))
        {
            roleId = staffRole?.DefaultWorkRoleId;
        }

        var dated = new RateRequest
        {
            Date = date,
            WorkStartUtc = request.WorkStartUtc,
            TimeZoneId = request.TimeZoneId,
            WorkRoleId = roleId,
            TimeStageId = request.TimeStageId,
            StageBillable = billable,
            Party = request.Party,
            Agreement = request.Agreement,
            Project = request.Project,
            Currency = request.Currency,
            EntryOverride = request.EntryOverride,
            StaffMemberId = request.StaffMemberId,
        };

        foreach (var currency in request.PreferredCurrencies)
        {
            dated.PreferredCurrencies.Add(currency);
        }

        foreach (var (kind, scope) in request.Scopes)
        {
            dated.Scopes[kind] = scope;
        }

        // Every scope a module registered is walked, in its order; one the request has no record of is skipped.
        var walk = _scopes.GetWalk();
        var cards = await _cards.ListInForceAsync(RateCalculator.Walk(dated, walk).ToArray(), date, cancellationToken);
        var result = await RateCalculator.CalculateAsync(dated, billable, cards, (from, to, day) => ExchangeAsync(from, to, day, cancellationToken), walk);

        if (staff is not null)
        {
            result.CostRate = await GetCostAsync(staff, date, result.BillRate?.Currency ?? request.Currency, cancellationToken);
        }

        return result;
    }

    private async ValueTask<decimal?> ExchangeAsync(string from, string to, DateOnly date, CancellationToken cancellationToken)
        => (await _exchangeRates.GetRateAsync(from, to, date, cancellationToken))?.Rate;

    // The work date is the local date of its start in the work's time zone (the site's when none is given), daylight
    // saving time included.
    private async Task<DateOnly> GetWorkDateAsync(RateRequest request)
    {
        var zoneId = string.IsNullOrWhiteSpace(request.TimeZoneId)
            ? (await _localClock.GetLocalTimeZoneAsync()).TimeZoneId
            : request.TimeZoneId.Trim();
        var zone = TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var found) ? found : TimeZoneInfo.Utc;
        var start = DateTime.SpecifyKind(request.WorkStartUtc ?? _clock.UtcNow, DateTimeKind.Utc);

        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(start, zone));
    }

    // A stage is billed when it counts toward the Billable category; with no such category, every stage is.
    private async Task<bool> IsBillableAsync(string stageId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(stageId))
        {
            return true;
        }

        var billable = (await _categories.GetAllAsync(cancellationToken))
            .FirstOrDefault(category => string.Equals(category.Code, RatesConstants.BillableCategory, StringComparison.OrdinalIgnoreCase)
                || string.Equals(category.Name, RatesConstants.BillableCategory, StringComparison.OrdinalIgnoreCase));

        if (billable is null || await _stages.FindByIdAsync(stageId, cancellationToken) is not { } stage)
        {
            return true;
        }

        return stage.CategoryIds?.Contains(billable.ItemId, StringComparer.Ordinal) == true;
    }

    // The cost of the person's hour on the work date, in the bill rate's currency when it converts, else in the site's.
    private async Task<RateAmount> GetCostAsync(StaffMember staff, DateOnly date, string currency, CancellationToken cancellationToken)
    {
        if (!staff.TryGet<StaffPayRates>(out var pay)
            || pay?.CostOn(date) is not { } cost)
        {
            return null;
        }

        // Pay has no currency of its own: a code left on an old record is neither shown nor edited, so it isn't read.
        var payCurrency = await _exchangeRates.GetBaseCurrencyAsync(cancellationToken);

        if (string.IsNullOrEmpty(payCurrency))
        {
            return currency is null ? null : new RateAmount(CurrencyScale.Round(cost, currency), currency);
        }

        if (currency is not null
            && !string.Equals(currency, payCurrency, StringComparison.OrdinalIgnoreCase)
            && await ExchangeAsync(payCurrency, currency, date, cancellationToken) is { } rate)
        {
            return new RateAmount(CurrencyScale.Round(cost * rate, currency), currency);
        }

        return new RateAmount(CurrencyScale.Round(cost, payCurrency), payCurrency);
    }
}
