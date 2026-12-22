using System.ComponentModel.DataAnnotations;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Checks the billing terms of an agreement, for the editor and recipes alike.
/// </summary>
internal sealed class AgreementBillingTermsValidator : IAgreementTermsValidator
{
    private readonly IServiceProvider _services;
    private readonly IStringLocalizer S;

    // Resolved when needed: the agreement manager checks agreements with this one.
    public AgreementBillingTermsValidator(IServiceProvider services, IStringLocalizer<AgreementBillingTermsValidator> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<IReadOnlyList<ValidationResult>> ValidateAsync(Agreement agreement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var errors = new List<ValidationResult>();

        if (agreement.TryGet<AgreementBillingTerms>(out var terms))
        {
            if (terms.CollectionMode is { } mode && !Enum.IsDefined(mode))
            {
                errors.Add(new ValidationResult(S["Choose how the agreement is collected."], [nameof(AgreementBillingTerms.CollectionMode)]));
            }

            if (terms.BillFrom > agreement.EndDate)
            {
                errors.Add(new ValidationResult(S["The agreement can't be billed from a day after its end."], [nameof(AgreementBillingTerms.BillFrom)]));
            }
        }

        return Task.FromResult<IReadOnlyList<ValidationResult>>(errors);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<ValidationResult>> ValidateChangeAsync(AgreementChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        // What days before today come to is billed at once, and charged to the customer when the agreement is collected
        // automatically, as a renewal is when the one before was. The site itself only does what was agreed before.
        if (change.IsBySite
            || await FindRecordAsync(change, cancellationToken) is not { } record
            || AgreementBillingReader.CollectionModeOf(change.After, record) != AgreementCollectionMode.AutoPay
            || await _services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(change.User, InvoicingPermissions.IssueInvoices)
            || !await BillsThePastAsync(change, record, cancellationToken))
        {
            return [];
        }

        return [new ValidationResult(change.Before is null && string.IsNullOrEmpty(change.After.ParentAgreementId)
            ? S["This agreement is charged automatically, and days before today are billed as soon as it is active, which charges the customer. Have it start today, turn off its automatic renewal if it ended already, or have someone who may issue invoices activate it."]
            : S["This agreement is charged automatically, and with this change days before today are billed too, which charges the customer. You need permission to issue invoices to make it."])];
    }

    // What was billed of the agreement, or what its billing would start with. One that was just activated has no record until
    // the notice of that is told, and what is changed meanwhile counts for it.
    private async Task<AgreementBillingRecord> FindRecordAsync(AgreementChange change, CancellationToken cancellationToken)
    {
        var records = _services.GetRequiredService<AgreementBillingStore>();

        if (change.Before is not null && await records.FindByIdAsync(change.After.ItemId, cancellationToken) is { } record)
        {
            return record;
        }

        if (change.After.Status != AgreementStatus.Active || string.IsNullOrEmpty(change.After.AccountId))
        {
            return null;
        }

        var parent = string.IsNullOrEmpty(change.After.ParentAgreementId) ? null : await records.FindByIdAsync(change.After.ParentAgreementId, cancellationToken);

        return AgreementBillingReader.Open(change.After, parent, new AgreementBillingStart(), await AgreementBillingWork.SettingsAsync(_services), await AgreementBillingWork.TodayAsync(_services), _services.GetRequiredService<IClock>().UtcNow);
    }

    private async Task<bool> BillsThePastAsync(AgreementChange change, AgreementBillingRecord record, CancellationToken cancellationToken)
    {
        var today = AgreementPeriods.DayOf(change.After, _services.GetRequiredService<IClock>().UtcNow);

        if (change.Before is null && !AgreementBillingReader.HasMoney(change.After))
        {
            return false;
        }

        // Whoever says it goes from an earlier day has the running periods worked out again, though nothing is due of them yet.
        if (change.Before is not null && change.EffectiveDate < today)
        {
            return true;
        }

        try
        {
            var reader = _services.GetRequiredService<AgreementBillingReader>();
            var outcome = await change.GetOutcomeAsync(cancellationToken);

            // The hourly task renews one whose end is moved into the past, or that comes into force after its end, from the day
            // after that, at the prices of its renewal. One that is suspended is renewed once it is resumed.
            if ((change.Before is null || outcome.Amendment is not null) && RenewsLate(change.After, today))
            {
                return true;
            }

            var day = await AgreementBillingWork.TodayAsync(_services);
            var before = outcome.Before is null
                ? new Dictionary<string, (decimal Least, decimal Most)>(StringComparer.Ordinal)
                : await reader.ReadPastAsync(outcome.Before, record, day, null, cancellationToken);
            var after = await reader.ReadPastAsync(outcome.After, record, day, outcome.Amendment, cancellationToken);

            return after.Keys.Union(before.Keys, StringComparer.Ordinal).Any(key => after.GetValueOrDefault(key).Least > before.GetValueOrDefault(key).Most);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Nobody knows what it would charge, so it needs the permission.
            _services.GetRequiredService<ILogger<AgreementBillingTermsValidator>>().LogError(exception, "What a change of the agreement {AgreementId} bills couldn't be worked out.", change.After.ItemId);

            return true;
        }
    }

    private static bool RenewsLate(Agreement agreement, DateOnly today)
        => agreement is { Status: AgreementStatus.Active or AgreementStatus.Paused, RenewedById: null or "", RenewalPolicy.AutoRenew: true, EndDate: { } end }
            && AgreementBillingCalculator.RunsBetween(agreement, end.AddDays(1), today.AddDays(-1))
            && AgreementBillingReader.HasMoney(agreement);
}
