using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Transactions.AI;

/// <summary>
/// Says what a call that changes what a transaction owes, or writes to its payer, would do: the transaction, the amount
/// and what is owed afterwards, read from the ledger.
/// </summary>
internal sealed class TransactionCallDescriber : IAIToolCallDescriber
{
    private readonly ITransactionManager _transactions;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TransactionCallDescriber"/> class.
    /// </summary>
    /// <param name="transactions">Finds the transaction.</param>
    /// <param name="localClock">The clock of the user or the site.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TransactionCallDescriber(
        ITransactionManager transactions,
        ILocalClock localClock,
        IStringLocalizer<TransactionCallDescriber> stringLocalizer)
    {
        _transactions = transactions;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = AIModuleTools.ReadString(arguments, "transactionId");

        if (id is null || await _transactions.FindByIdAsync(id, cancellationToken) is not { } transaction)
        {
            return S["This will be refused: no transaction has the id '{0}'.", id];
        }

        return toolName switch
        {
            RecordTransactionPaymentTool.TheName => DescribePayment(arguments, transaction),
            AdjustTransactionTool.TheName => DescribeAdjustment(arguments, transaction),
            CancelTransactionTool.TheName => transaction.OutstandingAmount > 0m
                ? S["Cancel '{0}' of {1}: the {2} still owed is no longer asked for. This can't be undone.", transaction.Title, PayerOf(transaction), Owed(transaction)]
                : S["Cancel '{0}' of {1}. This can't be undone.", transaction.Title, PayerOf(transaction)],
            ReverseTransactionEntryTool.TheName => await DescribeReversalAsync(arguments, transaction),
            CancelTransactionAutoChargeTool.TheName => transaction.AutoCharge is { } charge
                ? S["Stop the automatic charge of {0} for '{1}' planned for {2}. The {0} is still owed.", Owed(transaction), transaction.Title, await AIToolCallText.LocalTimeAsync(_localClock, charge.NextAttemptUtc)]
                : S["This will be refused: no automatic charge is planned for '{0}'.", transaction.Title],
            SendTransactionNoticeTool.TheName => DescribeNotice(arguments, transaction),
            _ => null,
        };
    }

    private string DescribePayment(AIFunctionArguments arguments, Transaction transaction)
    {
        var owed = transaction.OutstandingAmount;
        var keepsExcess = AIModuleTools.TryReadBool(arguments, "creditExcess", out var credit) && credit == true;

        if (ReadAmount(arguments, transaction) is not { } amount || owed <= 0m || (amount > owed && !keepsExcess))
        {
            return DoesNotFit(transaction);
        }

        if (SaysAll(arguments) != (amount >= owed))
        {
            return S["This will be refused: {0} is everything '{1}' still owes, and the amount and what the call says about it don't agree.", AIToolCallText.Money(owed, transaction.Currency), transaction.Title];
        }

        if (amount == owed)
        {
            return S["Record that {0} paid {1} outside the site for '{2}'. Nothing is owed on it then.", PayerOf(transaction), AIToolCallText.Money(amount, transaction.Currency), transaction.Title];
        }

        return amount > owed
            ? S["Record that {0} paid {1} outside the site for '{2}'. Nothing is owed on it then, and {3} is kept as their credit.", PayerOf(transaction), AIToolCallText.Money(amount, transaction.Currency), transaction.Title, AIToolCallText.Money(amount - owed, transaction.Currency)]
            : S["Record that {0} paid {1} outside the site for '{2}', which then still owes {3}.", PayerOf(transaction), AIToolCallText.Money(amount, transaction.Currency), transaction.Title, AIToolCallText.Money(owed - amount, transaction.Currency)];
    }

    private string DescribeAdjustment(AIFunctionArguments arguments, Transaction transaction)
    {
        var owed = transaction.OutstandingAmount;

        if (ReadAmount(arguments, transaction) is not { } amount || amount > owed)
        {
            return DoesNotFit(transaction);
        }

        if (SaysAll(arguments) != (amount == owed))
        {
            return S["This will be refused: {0} is everything '{1}' still owes, and the amount and what the call says about it don't agree.", AIToolCallText.Money(owed, transaction.Currency), transaction.Title];
        }

        var (money, left) = (AIToolCallText.Money(amount, transaction.Currency), AIToolCallText.Money(owed - amount, transaction.Currency));

        return AIModuleTools.ReadString(arguments, "kind")?.ToUpperInvariant() switch
        {
            "DISCOUNT" => S["Take {0} off '{1}' of {2} as a discount. It then still owes {3}.", money, transaction.Title, PayerOf(transaction), left],
            "WAIVER" => S["Waive {0} of '{1}' of {2}. It then still owes {3}.", money, transaction.Title, PayerOf(transaction), left],
            "CREDIT" => S["Take {0} off '{1}' of {2} as a credit. It then still owes {3}.", money, transaction.Title, PayerOf(transaction), left],
            "WRITEOFF" => S["Write off {0} of '{1}' of {2} as uncollectible. It then still owes {3}.", money, transaction.Title, PayerOf(transaction), left],
            _ => null,
        };
    }

    private async Task<string> DescribeReversalAsync(AIFunctionArguments arguments, Transaction transaction)
    {
        var id = AIModuleTools.ReadString(arguments, "eventId");
        var entry = id is null ? null : transaction.Events.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));

        if (entry?.Amount is not { } recorded)
        {
            return S["This will be refused: '{0}' has no payment or adjustment with the id '{1}'.", transaction.Title, id];
        }

        var money = AIToolCallText.Money(Math.Abs(recorded), transaction.Currency);

        if (ReadAmount(arguments, transaction) != Math.Abs(recorded))
        {
            return S["This will be refused: the entry to take back is of {0}, and the amount given is not.", money];
        }

        var day = await AIToolCallText.LocalTimeAsync(_localClock, entry.CreatedUtc);

        return entry.Type == TransactionEventType.Adjusted
            ? S["Take back the adjustment of {0} made on '{1}' on {2}. {3} owes that much again.", money, transaction.Title, day, PayerOf(transaction)]
            : S["Take back the payment of {0} recorded on '{1}' on {2}. {3} owes that much again.", money, transaction.Title, day, PayerOf(transaction)];
    }

    private string DescribeNotice(AIFunctionArguments arguments, Transaction transaction)
        => AIModuleTools.ReadString(arguments, "notice")?.ToUpperInvariant() switch
        {
            "INVOICE" => S["Send {0} the invoice of '{1}' with the link that pays it.", PayerOf(transaction), transaction.Title],
            "REMINDER" when transaction.OutstandingAmount > 0m => S["Remind {0} that '{1}' still owes {2}.", PayerOf(transaction), transaction.Title, Owed(transaction)],
            "REMINDER" => S["This will be refused: nothing is owed on '{0}'.", transaction.Title],
            _ => null,
        };

    // The tools take the whole balance only when the call says so, and say no when it says so about a part.
    private static bool SaysAll(AIFunctionArguments arguments)
        => AIModuleTools.TryReadBool(arguments, "entireBalance", out var all) && all == true;

    private string DoesNotFit(Transaction transaction)
        => S["This will be refused: '{0}' still owes {1}, and the amount given does not fit that.", transaction.Title, Owed(transaction)];

    private string PayerOf(Transaction transaction)
        => new[] { transaction.PayerContact?.Name, transaction.GuestContactName, transaction.PayerContact?.Email, transaction.GuestContactEmail }
            .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? S["the payer"];

    private static string Owed(Transaction transaction)
        => AIToolCallText.Money(transaction.OutstandingAmount, transaction.Currency);

    // Null when it isn't an amount in the transaction's own currency.
    private static decimal? ReadAmount(AIFunctionArguments arguments, Transaction transaction)
        => AIModuleTools.TryReadDecimal(arguments, "amount", out var amount) && amount is > 0m &&
            string.Equals(AIModuleTools.ReadString(arguments, "currency"), transaction.Currency, StringComparison.OrdinalIgnoreCase)
            ? amount
            : null;
}
