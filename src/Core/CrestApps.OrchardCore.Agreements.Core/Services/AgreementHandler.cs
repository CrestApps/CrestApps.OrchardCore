using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Numbering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Numbers, stamps and checks agreements, for the editor and recipes alike. A recipe's values are applied here.
/// </summary>
internal sealed class AgreementHandler : CatalogEntryHandlerBase<Agreement>
{
    // The most hours a block or a month's allowance may cover.
    private const decimal MaxHours = 100_000;

    private readonly ISession _session;
    private readonly INumberSequence _numberSequence;
    private readonly IClock _clock;
    private readonly SiteCalendar _siteCalendar;
    private readonly IEnumerable<IAgreementTermsValidator> _termsValidators;
    private readonly IEnumerable<IAgreementKind> _kinds;
    private readonly AgreementStore _store;
    private readonly AgreementBillingOptions _billing;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public AgreementHandler(
        ISession session,
        INumberSequence numberSequence,
        IClock clock,
        SiteCalendar siteCalendar,
        IEnumerable<IAgreementTermsValidator> termsValidators,
        IEnumerable<IAgreementKind> kinds,
        AgreementStore store,
        IOptions<AgreementBillingOptions> billing,
        IServiceProvider services,
        IStringLocalizer<AgreementHandler> stringLocalizer)
    {
        _session = session;
        _numberSequence = numberSequence;
        _clock = clock;
        _siteCalendar = siteCalendar;
        _termsValidators = termsValidators;
        _kinds = kinds;
        _store = store;
        _billing = billing.Value;
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task InitializingAsync(InitializingContext<Agreement> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        // The site's, whoever makes it and however: an agreement is with the company, and is billed by the site's days. One
        // imported without a time zone keeps none, because its closed periods were counted that way.
        if (string.IsNullOrEmpty(context.Model.TimeZoneId)
            && (context.Data as JsonObject)?.Any(pair => string.Equals(pair.Key, nameof(Agreement.TimeZoneId), StringComparison.OrdinalIgnoreCase)) != true)
        {
            context.Model.TimeZoneId = await _siteCalendar.GetTimeZoneIdAsync();
        }

        // An export made before coverage rules names what the agreement covers in the terms of other modules only.
        if (context.Data is JsonObject { Count: > 0 } data
            && !data.Any(pair => string.Equals(pair.Key, nameof(Agreement.CoverageRules), StringComparison.OrdinalIgnoreCase))
            && _services.GetService<IAgreementShapeState>() is { } state
            && await state.CoverageVerifiedAsync())
        {
            context.Model.CoverageRules = [.. _services.GetServices<IAgreementCoverageFallback>().SelectMany(source => source.GetRules(context.Model) ?? [])];
        }
    }

    /// <inheritdoc/>
    public override Task InitializedAsync(InitializedContext<Agreement> context, CancellationToken cancellationToken = default)
    {
        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        if (context.Model.StartDate == default)
        {
            context.Model.StartDate = AgreementPeriods.DayOf(context.Model, _clock.UtcNow);
        }

        context.Model.Hours ??= new AgreementHours();
        context.Model.HoursWarnings ??= new AgreementHoursWarnings();

        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public override async Task UpdatingAsync(UpdatingContext<Agreement> context, CancellationToken cancellationToken = default)
    {
        var stored = _store.StoredOf(context.Model.ItemId);

        // A save without data has an empty object here, not null.
        var isImport = context.Data is not (null or JsonObject { Count: 0 });

        if (isImport)
        {
            CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        }

        AgreementLineIds.Assign(context.Model, stored, isImport);

        // Only an import leaves out what it doesn't know of: a day cleared in the editor is cleared.
        if (isImport)
        {
            KeepHistory(context.Model, stored);
            KeepOmitted(context.Model, stored);
            context.Model.Currency = CurrencyOf(context.Model);
        }

        context.Model.Name = context.Model.Name?.Trim();
        context.Model.ModifiedUtc = _clock.UtcNow;
        AgreementEntitlementMapping.KeepOneSource(context.Model, stored);
        StartAdded(context.Model, stored);

        // A new end is told of again.
        if (stored is not null && stored.EndDate != context.Model.EndDate)
        {
            context.Model.ExpiringNotifiedUtc = null;
        }

        await SettlePartsAsync(context.Model, stored, isImport ? context.Data[nameof(Agreement.Properties)] as JsonObject : null, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task CreatingAsync(CreatingContext<Agreement> context, CancellationToken cancellationToken = default)
    {
        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        context.Model.Name = context.Model.Name?.Trim();
        context.Model.Currency = CurrencyOf(context.Model);
        AgreementLineIds.Assign(context.Model, null, isImport: true);
        AgreementEntitlementMapping.KeepOneSource(context.Model, null);

        if (string.IsNullOrWhiteSpace(context.Model.Number))
        {
            context.Model.Number = await _numberSequence.NextAsync(AgreementsConstants.NumberSeries, AgreementsConstants.NumberPrefix, 5, new NumberSequenceOptions
            {
                SeedAsync = async token =>
                {
                    var numbers = await _session.QueryIndex<AgreementIndex>(index => index.Number.StartsWith(AgreementsConstants.NumberPrefix), collection: AgreementsConstants.CollectionName).ListAsync(token);

                    return NumberSequenceExtensions.HighestNumber(numbers.Select(index => index.Number), AgreementsConstants.NumberPrefix);
                },
            }, cancellationToken);
        }

        await SettlePartsAsync(context.Model, null, null, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<Agreement> context, CancellationToken cancellationToken = default)
    {
        var agreement = context.Model;
        var stored = _store.StoredOf(agreement.ItemId);

        // A recipe checks a copy before it changes the agreement itself.
        AgreementLineIds.Assign(agreement, stored, isImport: !_store.IsRead(agreement));

        if (!AgreementEntitlementMapping.KeepOneSource(agreement, stored))
        {
            context.Result.Fail(new ValidationResult(S["The agreement covers hours by its entitlements. Change those instead."], [nameof(Agreement.Hours)]));
        }

        if (stored is not null && !_store.IsExpectedVersion(stored))
        {
            context.Result.Fail(new ValidationResult(S["Someone else changed the agreement while you were saving, so your changes weren't saved. Check it and make them again."]));
        }

        var hours = agreement.Hours;

        if (string.IsNullOrWhiteSpace(agreement.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(Agreement.Name)]));
        }

        if (agreement.EndDate < agreement.StartDate)
        {
            context.Result.Fail(new ValidationResult(S["The agreement can't end before it starts."], [nameof(Agreement.EndDate)]));
        }

        // Its renewal starts the day after the end it was renewed at.
        if (!string.IsNullOrEmpty(stored?.RenewedById) && stored.EndDate != agreement.EndDate)
        {
            context.Result.Fail(new ValidationResult(S["The agreement was renewed, so its end can't change. Change the renewal instead."], [nameof(Agreement.EndDate)]));
        }

        if (await StartsBeforeItsParentEndsAsync(agreement, stored, cancellationToken))
        {
            context.Result.Fail(new ValidationResult(S["A renewal starts after the agreement it renews ends."], [nameof(Agreement.StartDate)]));
        }

        if (agreement.RenewalPolicy?.TermMonths is < 1 or > AgreementsConstants.MaxRenewalMonths)
        {
            context.Result.Fail(new ValidationResult(S["The renewal term is between 1 and {0} months.", AgreementsConstants.MaxRenewalMonths], [nameof(Agreement.RenewalPolicy)]));
        }

        if (agreement.RenewalPolicy is { } policy && Math.Abs(policy.UpliftPercent) > AgreementsConstants.MaxUpliftPercent)
        {
            context.Result.Fail(new ValidationResult(S["The renewal uplift is between -{0}% and {0}%.", AgreementsConstants.MaxUpliftPercent], [nameof(Agreement.RenewalPolicy)]));
        }

        if (agreement.RenewalPolicy is { AutoRenew: true, ByProposal: true })
        {
            context.Result.Fail(new ValidationResult(S["The agreement renews on its own or by a proposal, not both."], [nameof(Agreement.RenewalPolicy)]));
        }

        if (agreement.ExpiringNoticeDays is < 0 or > 365)
        {
            context.Result.Fail(new ValidationResult(S["The notice before the end is between 0 and 365 days."], [nameof(Agreement.ExpiringNoticeDays)]));
        }

        if (!Enum.IsDefined(hours.Kind))
        {
            context.Result.Fail(new ValidationResult(S["Choose how the agreement covers hours."], [nameof(Agreement.Hours)]));
        }
        else if (hours.Kind != AgreementHoursKind.None && (hours.Hours <= 0 || hours.Hours > MaxHours))
        {
            context.Result.Fail(new ValidationResult(S["Enter the hours the agreement covers, more than none and at most {0}.", MaxHours], [nameof(Agreement.Hours)]));
        }

        if (!AgreementsConstants.RoundingMinutes.Contains(hours.RoundingMinutes))
        {
            context.Result.Fail(new ValidationResult(S["Round time to none, 6, 15 or 30 minutes."], [nameof(Agreement.Hours)]));
        }

        // An agreement made before kinds has none; a kind it names must be registered.
        if (!string.IsNullOrEmpty(agreement.Kind) && !AgreementKindRules.IsKnown(_kinds, agreement.Kind))
        {
            context.Result.Fail(new ValidationResult(S["Choose a kind of agreement."], [nameof(Agreement.Kind)]));
        }

        foreach (var error in AgreementBillingRules.Validate(agreement, stored, _billing, S))
        {
            context.Result.Fail(error);
        }

        foreach (var error in AgreementCurrencyRules.Validate(agreement, stored, _termsValidators, S))
        {
            context.Result.Fail(error);
        }

        ValidateEntitlements(agreement, hours.RoundingMinutes, context);

        foreach (var validator in _termsValidators)
        {
            foreach (var error in await validator.ValidateAsync(agreement, cancellationToken) ?? [])
            {
                context.Result.Fail(error);
            }
        }

        if (stored is not null && context.Result.Succeeded && !await CanKeepAsync(stored, agreement, cancellationToken))
        {
            context.Result.Fail(new ValidationResult(S["The usage of the agreement can't be read now, so its terms can't change. Try again later."], [nameof(Agreement.Entitlements)]));
        }

        // Why it changes and from when, whoever said so: the editor, a tool or another module.
        if (stored is { Status: not AgreementStatus.Draft and not AgreementStatus.PendingSignature })
        {
            foreach (var error in _services.GetService<AgreementChanges>()?.ValidateStated(agreement) ?? [])
            {
                context.Result.Fail(error);
            }
        }

        // What it comes to is asked only once the rest is right.
        if (context.Result.Succeeded && ChangeOf(stored, agreement) is { } change)
        {
            foreach (var validator in _termsValidators)
            {
                foreach (var error in await validator.ValidateChangeAsync(change, cancellationToken) ?? [])
                {
                    context.Result.Fail(error);
                }
            }
        }
    }

    // Other modules' parts follow the rest of the agreement. Resolved when needed: they may use its services.
    private async Task SettlePartsAsync(Agreement agreement, Agreement stored, JsonObject imported, CancellationToken cancellationToken)
    {
        foreach (var part in _services.GetServices<IAgreementPartDescriber>())
        {
            await part.SettleAsync(agreement, stored, imported?[part.PartName] as JsonObject, cancellationToken);
        }
    }

    private static string CurrencyOf(Agreement agreement)
        => string.IsNullOrWhiteSpace(agreement.Currency) ? null : agreement.Currency.Trim().ToUpperInvariant();

    // The days of two versions never overlap, or their work would count in both. Only a change of them is checked: an
    // agreement that is wrong already can still be canceled.
    private async Task<bool> StartsBeforeItsParentEndsAsync(Agreement agreement, Agreement stored, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(agreement.ParentAgreementId)
            || stored is not null && stored.StartDate == agreement.StartDate && string.Equals(stored.ParentAgreementId, agreement.ParentAgreementId, StringComparison.Ordinal))
        {
            return false;
        }

        return await _store.FindByIdAsync(agreement.ParentAgreementId, cancellationToken) is { } parent
            && (AgreementPeriods.LastDayOf(parent) is not { } last || agreement.StartDate <= last);
    }

    // The save closes the periods of the terms it changes, as it will find them. The usage providers may use the agreements'
    // manager, so what reads them is resolved only here.
    private async Task<bool> CanKeepAsync(Agreement stored, Agreement agreement, CancellationToken cancellationToken)
    {
        if (_services.GetService<AgreementChanges>() is not { } changes)
        {
            return true;
        }

        return await changes.CanKeepAsync(stored, AsSaved(agreement, stored), cancellationToken);
    }

    // The change of an agreement in force, or one that comes into force: it is activated or signed, is added so, or renews
    // another. Null for any other. Resolved when needed: what keeps the changes of an agreement is built from its manager.
    private AgreementChange ChangeOf(Agreement stored, Agreement agreement)
    {
        var wasInForce = stored is { Status: not (AgreementStatus.Draft or AgreementStatus.PendingSignature) };

        return wasInForce || agreement.Status == AgreementStatus.Active
            ? _services.GetService<AgreementChanges>()?.Of(wasInForce ? stored : null, AsSaved(agreement, stored))
            : null;
    }

    private Agreement AsSaved(Agreement agreement, Agreement stored)
    {
        var saved = JsonSerializer.Deserialize<Agreement>(JsonSerializer.Serialize(agreement));
        StartAdded(saved, stored);

        return saved;
    }

    // An import brings an agreement's terms. What happened to the agreement here since it was exported stays: its status
    // moves only by a command, and its closed periods, purchases and versions never go back.
    private static void KeepHistory(Agreement agreement, Agreement stored)
    {
        if (stored is null)
        {
            return;
        }

        agreement.Status = stored.Status;
        agreement.SignedUtc = stored.SignedUtc;
        agreement.CanceledUtc = stored.CanceledUtc;
        agreement.Suspensions = stored.Suspensions;
        agreement.ClosedPeriods = stored.ClosedPeriods;
        agreement.PeriodsSettled = stored.PeriodsSettled;
        agreement.LateWorkUntil = stored.LateWorkUntil;
        agreement.LateAdjustments = stored.LateAdjustments;
        agreement.VersionNumber = stored.VersionNumber;
        agreement.ParentAgreementId = stored.ParentAgreementId;
        agreement.RenewedById = stored.RenewedById;
        agreement.ExpiringNotifiedUtc = stored.ExpiringNotifiedUtc;
        agreement.HoursWarnings = stored.HoursWarnings;
        agreement.EntitlementWarnings = stored.EntitlementWarnings;

        foreach (var entitlement in agreement.Entitlements ?? [])
        {
            var bought = stored.Entitlements?.Find(candidate => candidate.Id == entitlement.Id && candidate.Kind == entitlement.Kind)?.Purchases ?? [];
            entitlement.Purchases = [.. bought, .. (entitlement.Purchases ?? []).Where(purchase => !bought.Exists(candidate => candidate.Id == purchase.Id))];
        }

        if (stored.TryGet<AgreementTopUpState>(out var topUps))
        {
            agreement.Put(topUps);
        }

        // A milestone that was reached or billed stays as it is; another keeps where it stands.
        agreement.Milestones ??= [];

        foreach (var milestone in stored.Milestones ?? [])
        {
            var index = agreement.Milestones.FindIndex(candidate => candidate.Id == milestone.Id);

            if (milestone.Status != MilestoneStatus.Pending)
            {
                if (index < 0)
                {
                    agreement.Milestones.Add(milestone);
                }
                else
                {
                    agreement.Milestones[index] = milestone;
                }
            }
            else if (index >= 0)
            {
                agreement.Milestones[index].Status = milestone.Status;
                agreement.Milestones[index].BillableItemId = milestone.BillableItemId;
            }
        }
    }

    // A recipe names an entitlement's terms, not the bookkeeping it doesn't know of: the day it counts from is kept.
    private static void KeepOmitted(Agreement agreement, Agreement stored)
    {
        foreach (var entitlement in (agreement.Entitlements ?? []).Where(entitlement => entitlement.From is null && !string.IsNullOrEmpty(entitlement.Id)))
        {
            entitlement.From = stored?.Entitlements?.Find(candidate => candidate.Id == entitlement.Id && candidate.Kind == entitlement.Kind)?.From;
        }
    }

    // An entitlement added to an agreement in force counts from the period it is added in: the periods before it are
    // over, and closed with what the agreement gave then.
    private void StartAdded(Agreement agreement, Agreement stored)
    {
        if (stored is null || stored.Status is AgreementStatus.Draft or AgreementStatus.PendingSignature)
        {
            return;
        }

        var before = AgreementBalanceService.EntitlementsOf(stored);

        foreach (var entitlement in agreement.Entitlements)
        {
            var same = before.FirstOrDefault(candidate => candidate.Id == entitlement.Id);

            if (same is not null && same.Kind != entitlement.Kind)
            {
                // Another kind of entitlement in its place: its periods can't go on from the ones closed before it.
                entitlement.Id = AgreementLineIds.Of(entitlement.Id + "|" + entitlement.Kind);
            }
            else if (same is not null || entitlement.From is not null)
            {
                continue;
            }

            var today = AgreementPeriods.DayOf(agreement, _clock.UtcNow);
            var start = EntitlementCalculator.CalendarPeriodOf(entitlement.Period, today).Start;
            entitlement.From = start > agreement.StartDate ? start : null;
        }
    }

    // Checks the entitlements as the balance computes them.
    private void ValidateEntitlements(Agreement agreement, int roundingMinutes, ValidatingContext<Agreement> context)
    {
        foreach (var entitlement in agreement.Entitlements)
        {
            entitlement.Rollover ??= new EntitlementRollover();

            var error = EntitlementCalculator.Validate(entitlement, roundingMinutes) switch
            {
                "negative-amount" => S["An entitlement's amount and its purchases can't be negative."],
                "invalid-rounding" => S["Round time to none, 6, 15 or 30 minutes."],
                "cap-percent-required" => S["Enter the most a period carries over, in percent of its allowance."],
                "invalid-cap-percent" => S["The most a period carries over is between 1% and 100% of its allowance."],
                "invalid-expires-after-periods" => S["Carried amounts expire after at least one period, or never."],
                "invalid-purchase-range" => S["A purchase can't end before it starts."],
                _ => null,
            };

            if (error is not null)
            {
                context.Result.Fail(new ValidationResult(error, [nameof(Agreement.Entitlements)]));
            }

            if (entitlement.TopUp is { } topUp && (topUp.ThresholdPercent is < 1 or > 100 || topUp.Amount <= 0 || topUp.ValidMonths < 1 || topUp.Price < 0))
            {
                context.Result.Fail(new ValidationResult(S["An automatic top-up needs a threshold between 1% and 100%, an amount, at least one month of validity and a price that isn't negative."], [nameof(Agreement.Entitlements)]));
            }
        }

        if (agreement.Entitlements.GroupBy(entitlement => entitlement.Id, StringComparer.Ordinal).Any(group => group.Count() > 1))
        {
            context.Result.Fail(new ValidationResult(S["Each entitlement needs its own id."], [nameof(Agreement.Entitlements)]));
        }
    }
}
