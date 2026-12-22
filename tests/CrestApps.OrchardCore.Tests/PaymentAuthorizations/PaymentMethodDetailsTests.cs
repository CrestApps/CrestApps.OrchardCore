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
    [InlineData("acct123456789012", false)]
    [InlineData("acct_1234-5678-9012", false)]
    [InlineData("BankAccount:123456789", false)]
    [InlineData("tok12ab34567890123456", false)]
    [InlineData("acct123456789012-0f8fad5b-d9cb-469f-a165-70867728950e", false)]
    [InlineData("BankAccount:0f8fad5b-d9cb-469f-a165-708677289501", true)]
    [InlineData("BankAccount:12345678901244709165708677289a01", true)]
    [InlineData("4tz9kqm2w7x1v5n8r3c6b0hjde", true)]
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
    [InlineData("invoices for your support plan", false)]
    [InlineData("the agreement of 2026-12-31, number 10024", false)]
    [InlineData("Contoso plan, 12/31/2026 to 12/31/2027", false)]
    [InlineData("from checking 000123456", true)]
    [InlineData("card 4242 4242 4242 4242", true)]
    [InlineData("card 4242.4242.4242.4242", true)]
    [InlineData(null, false)]
    public void ADescription_MayHoldADate_ButNoAccountOrCardNumber(string value, bool found)
        => Assert.Equal(found, PaymentMethodDetails.HasAccountNumber(value));

    [Theory]
    [InlineData("Fabrikam 000123456789", "Fabrikam ********6789")]
    [InlineData("Nora 4242.4242.4242.4242 Payer", "Nora ****.****.****.4242 Payer")]
    [InlineData("Card 4242  4242 / 4242-4242", "Card ****  **** / ****-4242")]
    [InlineData("12345678 99", "****5678 99")]
    [InlineData("Invoice INV-2026-000123", "Invoice INV-2026-000123")]
    [InlineData("Office +1 702-555-0100", "Office +1 702-555-0100")]
    [InlineData("Order 7, 2026-12-31", "Order 7, 2026-12-31")]
    [InlineData("Contoso", "Contoso")]
    [InlineData(null, null)]
    public void ANameOrATitle_LosesAnAccountOrCardNumber_AndNothingShorter(string value, string kept)
    {
        var masked = PaymentMethodDetails.MaskAccountNumber(value);

        Assert.Equal(kept, masked);
        Assert.False(PaymentMethodDetails.HasAccountNumber(masked));
    }

    [Theory]
    [InlineData("card 4242.4242.4242.4242", "card ****.****.****.4242")]
    [InlineData("Use card 4242 4242 4242 4242 please", "Use card **** **** **** 4242 please")]
    [InlineData("Account 000123456789", "Account ********6789")]
    [InlineData("Call 555-0100 by the 15th", "Call 555-0100 by the 15th")]
    [InlineData("Nothing to hide", "Nothing to hide")]
    [InlineData(null, null)]
    public void AFreeText_LosesLongNumbers(string value, string kept)
        => Assert.Equal(kept, PaymentMethodDetails.Mask(value));
}
