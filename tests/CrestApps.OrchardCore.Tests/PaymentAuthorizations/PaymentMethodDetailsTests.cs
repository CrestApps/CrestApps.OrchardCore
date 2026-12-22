using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;

namespace CrestApps.OrchardCore.Tests.PaymentAuthorizations;

/// <summary>
/// No account or card number is ever kept where only a reference, a name or the last four digits belong.
/// </summary>
public sealed class PaymentMethodDetailsTests
{
    [Theory]
    [InlineData("pm_1NxContoso", true)]
    [InlineData("BankAccount:4f1c2a", true)]
    [InlineData("4242424242424242", false)]
    [InlineData("card-4242424242424242", false)]
    [InlineData("000123456789", false)]
    [InlineData("pm 1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AReference_IsNeverANumber(string value, bool allowed)
        => Assert.Equal(allowed, PaymentMethodDetails.IsReference(value));

    [Theory]
    [InlineData("6789", true)]
    [InlineData(null, true)]
    [InlineData("67890", false)]
    [InlineData("67a9", false)]
    public void OnlyTheLastFourDigits_AreKept(string value, bool allowed)
        => Assert.Equal(allowed, PaymentMethodDetails.IsLast4(value));

    [Theory]
    [InlineData("Contoso Bank checking 6789", false)]
    [InlineData("Contoso 4242 4242 4242 4242", true)]
    [InlineData("Checking 000123456", true)]
    public void AName_HoldsNoLongNumber(string value, bool found)
        => Assert.Equal(found, PaymentMethodDetails.HasLongNumber(value));

    [Theory]
    [InlineData("Use card 4242 4242 4242 4242 please", "Use card **** **** **** 4242 please")]
    [InlineData("Account 000123456789", "Account ********6789")]
    [InlineData("Call 555-0100 by the 15th", "Call 555-0100 by the 15th")]
    [InlineData("Nothing to hide", "Nothing to hide")]
    [InlineData(null, null)]
    public void AFreeText_LosesLongNumbers(string value, string kept)
        => Assert.Equal(kept, PaymentMethodDetails.Mask(value));
}
