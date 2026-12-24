using CrestApps.OrchardCore.Ach.Models;
using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;

/// <summary>
/// Changes the debits of a bank file the bank returned entries of, or never processed. ACH Origination calls it under the
/// lock of the file and saves the unit of work, so the entry and its debit change together.
/// </summary>
public sealed class BankDebitAchEntryHandler : IAchEntryHandler
{
    private readonly IBankDebitStore _store;
    private readonly BankDebitRules _rules;
    private readonly BankDebitChanges _changes;
    private readonly IAchReturnClassifier _classifier;
    private readonly IBankingCalendar _calendar;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitAchEntryHandler"/> class.
    /// </summary>
    /// <param name="store">The debits.</param>
    /// <param name="rules">Says whether money may be taken.</param>
    /// <param name="changes">Saves debits with their observers.</param>
    /// <param name="classifier">Says what a return code asks for.</param>
    /// <param name="calendar">The banking days.</param>
    /// <param name="siteService">The site settings.</param>
    /// <param name="localClock">The site's local time.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BankDebitAchEntryHandler(
        IBankDebitStore store,
        BankDebitRules rules,
        BankDebitChanges changes,
        IAchReturnClassifier classifier,
        IBankingCalendar calendar,
        ISiteService siteService,
        ILocalClock localClock,
        IClock clock,
        IStringLocalizer<BankDebitAchEntryHandler> stringLocalizer)
    {
        _store = store;
        _rules = rules;
        _changes = changes;
        _classifier = classifier;
        _calendar = calendar;
        _siteService = siteService;
        _localClock = localClock;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string OwnerKind => BankDebitsConstants.AchOwnerKind;

    /// <inheritdoc />
    public async Task<string> CheckSendAsync(AchOriginatedFile file, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        foreach (var debit in await _store.ListByFileAsync(file.ItemId, cancellationToken))
        {
            if (debit.IsOpen && await _rules.CheckAsync(debit, effectiveDate: null, today, cancellationToken) is { IsAllowed: false } verdict)
            {
                if (verdict.Kind == BankDebitVerdictKind.Waits)
                {
                    return S["The debit from {0} can't be checked, so the file stays here: {1}", debit.PayerName, verdict.Reason];
                }

                return S["The debit from {0} may no longer be made: {1} Mark the file not sent and make a new one; the other debits wait for it.", debit.PayerName, verdict.Reason];
            }
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<string> ReturnAsync(AchOriginatedEntry entry, AchReturnItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(item);

        if (await ReloadAsync(entry, cancellationToken) is not { } debit
            || debit.Presentments.FirstOrDefault(candidate => candidate.OwnerId == entry.OwnerId) is not { } presentment)
        {
            return S["The bank debit no longer exists."];
        }

        if (!string.IsNullOrEmpty(presentment.ReturnCode) && presentment.FileId == entry.FileId)
        {
            return null;
        }

        // The file was recorded as not processed and the debit went on: into another file, or it ended.
        if (presentment.FileId != entry.FileId || presentment != debit.Current)
        {
            return S["The bank debit is no longer in the file this return is about. Ask the bank whether it made the debit twice."];
        }

        var wasCleared = debit.Status == BankDebitStatus.Cleared;

        if (!wasCleared && debit.Status is not (BankDebitStatus.Batched or BankDebitStatus.Transmitted or BankDebitStatus.Settling))
        {
            return S["The bank debit is {0} and can't be returned.", debit.Status.ToString()];
        }

        var classification = _classifier.Classify(item.Code);

        presentment.ReturnCode = item.Code;
        presentment.ReturnedUtc = _clock.UtcNow;

        if (!wasCleared && classification.Action == AchReturnAction.Retry)
        {
            var settings = (await _siteService.GetSettingsAsync<BankDebitSettings>()).Normalized();

            if (debit.Presentments.Count - 1 < Math.Min(settings.MaxRepresentments, classification.MaxRepresentments))
            {
                var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

                debit.Presentments.Add(new BankDebitPresentment { OwnerId = BankDebitPresentments.NextOwnerId(debit) });
                debit.Status = BankDebitStatus.Created;
                debit.NotBefore = _calendar.AddBusinessDays(today, settings.RepresentmentDelayDays);
                debit.ReturnCode = item.Code;
                await _changes.SaveAsync(debit, BankDebitChangeKind.Represented, cancellationToken: cancellationToken);

                return null;
            }
        }

        debit.Status = BankDebitStatus.Returned;
        debit.EndedUtc = _clock.UtcNow;
        debit.ReturnCode = item.Code;
        debit.Failure = classification.Action switch
        {
            AchReturnAction.Retry => BankDebitFailure.InsufficientFunds,
            AchReturnAction.AccountUnusable => BankDebitFailure.AccountUnusable,
            AchReturnAction.AuthorizationRevoked => BankDebitFailure.AuthorizationRevoked,
            _ => BankDebitFailure.Other,
        };
        debit.FailureReason = item.Code;

        // A person looks at whatever may be a dispute, and at money that went back after it was counted.
        debit.NeedsReview = wasCleared || classification.RequiresReview;
        debit.ReviewedUtc = null;
        debit.ReviewedBy = null;
        debit.ReviewNote = null;
        await _changes.SaveAsync(debit, BankDebitChangeKind.Returned, cancellationToken: cancellationToken);

        return null;
    }

    /// <inheritdoc />
    public async Task RejectAsync(AchOriginatedFile file, IReadOnlyList<AchOriginatedEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(entries);

        foreach (var entry in entries)
        {
            if (await ReloadAsync(entry, cancellationToken) is not { } debit
                || debit.Current is not { } presentment
                || presentment.OwnerId != entry.OwnerId
                || presentment.FileId != file.ItemId)
            {
                continue;
            }

            if (debit.Status is BankDebitStatus.Batched or BankDebitStatus.Transmitted or BankDebitStatus.Settling)
            {
                // Nothing was taken, so it waits for the next file like before.
                presentment.FileId = null;
                presentment.TraceNumber = null;
                presentment.EffectiveDate = null;
                presentment.BatchedUtc = null;
                presentment.TransmittedUtc = null;
                presentment.ClearsOn = null;
                debit.Status = BankDebitStatus.Created;
                await _changes.SaveAsync(debit, BankDebitChangeKind.Unbatched, cancellationToken: cancellationToken);
            }
            else if (debit.Status == BankDebitStatus.Cleared)
            {
                // Taken as paid although the money never came: it is undone like a late return, and never collected again by
                // itself.
                debit.Status = BankDebitStatus.Returned;
                debit.EndedUtc = _clock.UtcNow;
                debit.Failure = BankDebitFailure.Other;
                debit.FailureReason = S["The bank did not process the file."];
                debit.NeedsReview = true;
                debit.ReviewedUtc = null;
                debit.ReviewedBy = null;
                debit.ReviewNote = null;
                await _changes.SaveAsync(debit, BankDebitChangeKind.Returned, cancellationToken: cancellationToken);
            }
        }
    }

    // The unit of work may have read the debit before the lock of the file was taken.
    private async Task<BankDebit> ReloadAsync(AchOriginatedEntry entry, CancellationToken cancellationToken)
        => BankDebitPresentments.DebitIdOf(entry.OwnerId) is { Length: > 0 } id ? await _store.ReloadAsync(id, cancellationToken) : null;
}
