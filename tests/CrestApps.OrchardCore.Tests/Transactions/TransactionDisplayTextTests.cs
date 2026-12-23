using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.Tests.Transactions;

/// <summary>
/// What the storefront shows of a transaction's timeline.
/// </summary>
public sealed class TransactionDisplayTextTests
{
    [Fact]
    public void StorefrontMessage_OfAChargeThatWasNotTaken_NeverNamesThePaymentMethod()
    {
        // Arrange: an entry as every version recorded it, with the payment method of the account that owes it.
        var text = new TransactionDisplayText([], Options.Create(new TransactionSourceOptions()), new PassThroughStringLocalizer<TransactionDisplayText>(), new SourceTextLocalizerFactory());
        var failed = new TransactionEvent { Type = TransactionEventType.PaymentFailed, Amount = 150m, Message = "Could not charge Visa •••• 1881: declined." };
        var recorded = new TransactionEvent { Type = TransactionEventType.PaymentRecorded, Amount = 150m, Message = "Paid by bank transfer." };

        // Act and assert
        var shown = text.StorefrontMessage(failed, "USD");
        Assert.DoesNotContain("1881", shown, StringComparison.Ordinal);
        Assert.Contains("150.00", shown, StringComparison.Ordinal);
        Assert.Equal("Paid by bank transfer.", text.StorefrontMessage(recorded, "USD"));
    }
}
