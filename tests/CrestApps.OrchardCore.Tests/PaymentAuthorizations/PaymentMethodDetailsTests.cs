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
    [InlineData("NL91ABNA0417164300", false)]
    [InlineData("nl91abna0417164300", false)]
    [InlineData("iban_NL91ABNA0417164300", false)]
    [InlineData("BankAccount:NL91-ABNA-0417-1643-00", false)]
    [InlineData("nl91abna0417164301", true)]
    [InlineData("tz94kqm2w7x1v5n8r3c6b0hjde", true)]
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
    [InlineData("Contoso Bank, since 12/31/2026", false)]
    [InlineData("Contoso Bank 12345", true)]
    public void AName_HoldsNoLongNumber(string value, bool found)
        => Assert.Equal(found, PaymentMethodDetails.HasLongNumber(value));
}
