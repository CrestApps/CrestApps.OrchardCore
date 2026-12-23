using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Checkout.BankDebits.Services;
using CrestApps.OrchardCore.Payments;

namespace CrestApps.OrchardCore.Tests.Checkout.BankDebits;

/// <summary>
/// What an ended debit means for the automatic payment that asked for it.
/// </summary>
public sealed class BankDebitPaymentsTests
{
    [Theory]
    [InlineData(BankDebitFailure.NoLongerOwed, null, PaymentFailureKinds.AmountChanged)]
    [InlineData(BankDebitFailure.NoLongerOwed, "R01", PaymentFailureKinds.NotRepeatable)]
    [InlineData(BankDebitFailure.InsufficientFunds, "R01", PaymentFailureKinds.MethodInvalid)]
    [InlineData(BankDebitFailure.AccountUnusable, null, PaymentFailureKinds.MethodInvalid)]
    [InlineData(BankDebitFailure.AuthorizationRevoked, "R10", PaymentFailureKinds.AuthorizationRevoked)]
    public void KindOf_SaysWhatComesNext(BankDebitFailure failure, string returnCode, string expected)
    {
        // Arrange
        var debit = new BankDebit
        {
            Failure = failure,
            Presentments = [new BankDebitPresentment { ReturnCode = returnCode }, new BankDebitPresentment()],
        };

        // Act and assert
        Assert.Equal(expected, BankDebitPayments.KindOf(debit));
    }
}
