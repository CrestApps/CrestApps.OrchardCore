using CrestApps.OrchardCore.Ach.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Handlers;

/// <summary>
/// Moves the debits of a bank file along when the file is sent. ACH Origination calls it under the lock of the file and
/// saves the unit of work.
/// </summary>
public sealed class BankDebitFileObserver : IAchOriginationObserver
{
    private readonly IBankDebitStore _store;
    private readonly BankDebitChanges _changes;
    private readonly IBankingCalendar _calendar;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitFileObserver"/> class.
    /// </summary>
    /// <param name="store">The debits.</param>
    /// <param name="changes">Saves debits with their observers.</param>
    /// <param name="calendar">The banking days.</param>
    /// <param name="siteService">The site settings.</param>
    /// <param name="localClock">The site's local time.</param>
    /// <param name="clock">The clock.</param>
    public BankDebitFileObserver(
        IBankDebitStore store,
        BankDebitChanges changes,
        IBankingCalendar calendar,
        ISiteService siteService,
        ILocalClock localClock,
        IClock clock)
    {
        _store = store;
        _changes = changes;
        _calendar = calendar;
        _siteService = siteService;
        _localClock = localClock;
        _clock = clock;
    }

    /// <inheritdoc />
    public async Task OnFileChangedAsync(AchFileChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (change.Kind != AchFileChangeKind.Transmitted || change.File?.OwnerKind != BankDebitsConstants.AchOwnerKind)
        {
            return;
        }

        var settings = (await _siteService.GetSettingsAsync<BankDebitSettings>()).Normalized();
        var sentUtc = change.File.TransmittedUtc ?? _clock.UtcNow;
        var sentOn = DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(sentUtc, DateTimeKind.Utc)))).DateTime);

        foreach (var debit in await _store.ListByFileAsync(change.File.ItemId, cancellationToken))
        {
            if (debit.Status != BankDebitStatus.Batched || debit.Current is not { } presentment)
            {
                continue;
            }

            // A file that was sent late moves its money later than it says.
            var movesOn = presentment.EffectiveDate is { } effective && effective > sentOn ? effective : sentOn;

            presentment.TransmittedUtc = sentUtc;
            presentment.ClearsOn = _calendar.AddBusinessDays(_calendar.GetSettlementDate(movesOn), settings.ClearingDays);
            debit.Status = BankDebitStatus.Transmitted;
            await _changes.SaveAsync(debit, BankDebitChangeKind.Transmitted, cancellationToken: cancellationToken);
        }
    }
}
