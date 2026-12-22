using CrestApps.OrchardCore.Ach;
using CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// Collects debits with the Nacha files of ACH Origination, which the business sends to its own bank.
/// </summary>
public sealed class NachaBankDebitProvider : IBankDebitProvider
{
    // An identification number has 15 characters in every entry class of a debit.
    private const int MaxReferenceLength = 15;

    private readonly IAchFileService _files;
    private readonly IAchReturnItemStore _returns;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="NachaBankDebitProvider"/> class.
    /// </summary>
    /// <param name="files">The bank files.</param>
    /// <param name="returns">What the banks sent back.</param>
    /// <param name="siteService">The site settings.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public NachaBankDebitProvider(
        IAchFileService files,
        IAchReturnItemStore returns,
        ISiteService siteService,
        IStringLocalizer<NachaBankDebitProvider> stringLocalizer)
    {
        _files = files;
        _returns = returns;
        _siteService = siteService;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => BankDebitsConstants.Providers.Nacha;

    /// <inheritdoc />
    public LocalizedString DisplayName => S["ACH bank file"];

    /// <inheritdoc />
    public async Task<BankDebitSubmitResult> SubmitAsync(BankDebitSubmission submission, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(submission);

        var settings = (await _siteService.GetSettingsAsync<BankDebitSettings>()).Normalized();

        // The Nacha rules want a debit that is presented again in a batch of its own that says so.
        var batches = submission.Debits
            .GroupBy(debit => (debit.SecCode, IsRetry: debit.Presentments.Count > 1))
            .OrderBy(group => group.Key.SecCode, StringComparer.Ordinal)
            .ThenBy(group => group.Key.IsRetry)
            .Select(group => new AchFileCreateBatch
            {
                SecCode = group.Key.SecCode,
                EntryDescription = group.Key.IsRetry ? BankDebitsConstants.RetryEntryDescription : settings.EntryDescription,
                EffectiveDate = submission.EffectiveDate,
                Entries = [.. group.Select(Describe)],
            })
            .ToList();
        var result = await _files.CreateAsync(new AchFileCreateRequest
        {
            Profile = submission.Originator,
            OwnerKind = BankDebitsConstants.AchOwnerKind,
            GroupId = submission.Id,
            SourceKind = BankDebitsConstants.AchOwnerKind,
            RevealReason = S["Bank debits"],
            Batches = batches,
        }, cancellationToken);

        return result.Succeeded
            ? new BankDebitSubmitResult { FileId = result.File.ItemId, FileName = result.File.FileName, TraceNumbers = result.TraceNumbers }
            : new BankDebitSubmitResult { Errors = result.Errors };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyCollection<string>> ListHeldAsync(IReadOnlyList<BankDebit> debits, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(debits);

        var held = new HashSet<string>(StringComparer.Ordinal);
        var traced = debits.Where(debit => !string.IsNullOrEmpty(debit.Current?.TraceNumber)).ToList();

        // One without a trace number can't be told apart from what the bank sent back.
        held.UnionWith(debits.Except(traced).Select(debit => debit.ItemId));

        if (traced.Count == 0)
        {
            return held;
        }

        var items = (await _returns.ListByTraceNumbersAsync([.. traced.Select(debit => debit.Current.TraceNumber).Distinct(StringComparer.Ordinal)], cancellationToken))
            .ToLookup(item => item.TraceNumber, StringComparer.Ordinal);

        foreach (var debit in traced)
        {
            var presentment = debit.Current;

            if (items[presentment.TraceNumber].Any(item => AchReturnHolds.Holds(item, presentment.OwnerId, isDebit: true, presentment.BatchedUtc ?? debit.CreatedUtc)))
            {
                held.Add(debit.ItemId);
            }
        }

        return held;
    }

    private static AchFileCreateEntry Describe(BankDebit debit)
        => new()
        {
            OwnerId = debit.Current.OwnerId,
            BankAccountId = debit.BankAccountId,
            IsDebit = true,
            Amount = debit.Amount,
            Name = debit.AccountHolder ?? debit.PayerName,
            IndividualId = Reference(debit),
            DiscretionaryData = debit.SecCode == AchSecCodes.Web ? (debit.IsSingle ? AchWebPaymentTypes.Single : AchWebPaymentTypes.Recurring) : null,
        };

    // What the payer's statement may show. A reference that doesn't fit is not cut: half a number names another invoice.
    private static string Reference(BankDebit debit)
        => debit.StatementReference is { Length: > 0 and <= MaxReferenceLength } reference && reference.All(char.IsAscii)
            ? reference
            : debit.ItemId[..Math.Min(MaxReferenceLength, debit.ItemId.Length)];
}
