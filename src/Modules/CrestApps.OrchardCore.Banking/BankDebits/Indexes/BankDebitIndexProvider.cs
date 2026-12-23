using CrestApps.OrchardCore.Banking.BankDebits.Core.Indexes;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Banking.BankDebits.Indexes;

/// <summary>
/// Fills the index of bank debits.
/// </summary>
internal sealed class BankDebitIndexProvider : IndexProvider<BankDebit>
{
    internal const int MaxTextLength = 255;

    /// <summary>
    /// Initializes a new instance of the <see cref="BankDebitIndexProvider"/> class.
    /// </summary>
    public BankDebitIndexProvider()
    {
        CollectionName = BankDebitsConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<BankDebit> context)
    {
        context
            .For<BankDebitIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(debit => new BankDebitIndex
            {
                ItemId = debit.ItemId,
                Status = debit.Status.ToString(),
                IdempotencyKey = debit.IdempotencyKey,
                SourceKind = debit.Source.Kind,
                SourceId = debit.Source.Id,
                PayerName = Fit(debit.PayerName),
                Description = Fit(debit.Description),
                BankAccountId = debit.BankAccountId,
                AuthorizationId = debit.AuthorizationId,
                FileId = debit.Current?.FileId,
                TraceNumber = debit.Current?.TraceNumber,
                ReturnFailure = ReturnFailureOf(debit),
                DueDay = DueDayOf(debit),
                NeedsReview = debit.NeedsReview,
                CreatedUtc = debit.CreatedUtc,
            });
    }

    // Only when the bank said it. One that ended while it waited to be presented again ended for another reason.
    private static string ReturnFailureOf(BankDebit debit)
        => debit.Status == BankDebitStatus.Returned && !string.IsNullOrEmpty(debit.Current?.ReturnCode) ? debit.Failure.ToString() : null;

    private static int DueDayOf(BankDebit debit)
        => debit.Status switch
        {
            BankDebitStatus.Created => debit.NotBefore?.DayNumber ?? 0,
            BankDebitStatus.Transmitted => debit.Current?.EffectiveDate?.DayNumber ?? 0,
            BankDebitStatus.Settling => debit.Current?.ClearsOn?.DayNumber ?? 0,
            _ => 0,
        };

    private static string Fit(string value)
        => value is { Length: > MaxTextLength } ? value[..MaxTextLength] : value;
}
