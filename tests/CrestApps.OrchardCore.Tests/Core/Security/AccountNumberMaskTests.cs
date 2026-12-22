using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.Tests.Core.Security;

/// <summary>
/// No account or card number stays in a text people type, and no date, phone number or record number is taken for one.
/// </summary>
public sealed class AccountNumberMaskTests
{
    [Theory]
    [InlineData("Support 2026-01-01 - 2026-12-31")]
    [InlineData("Support 2026-01-01-2026-12-31")]
    [InlineData("Support 2026/01/01 to 2026/12/31, 2027/12/31")]
    [InlineData("Plan 01/01/2026 \u2013 12/31/2026")]
    [InlineData("Plan 1.1.2026\u201331.12.2026")]
    [InlineData("Plan 01/01/26 - 12/31/26")]
    [InlineData("The 2026-2027 school year, then 2027/2028")]
    [InlineData("The agreement of 2026-12-31, number 10024")]
    [InlineData("Call 702-555-0100 or +1 702 555 0100")]
    [InlineData("Invoice INV-2026-000123")]
    [InlineData("Contoso")]
    [InlineData("")]
    [InlineData(null)]
    public void ADateOrAShorterNumber_Stays(string text)
    {
        Assert.Equal(text, AccountNumberMask.Apply(text));
        Assert.Equal(text, AccountNumberMask.ApplyToTitle(text));
        Assert.False(AccountNumberMask.IsFound(text));
    }

    [Theory]
    [InlineData("Fabrikam 000123456789", "Fabrikam ********6789")]
    [InlineData("12345678 99", "****5678 99")]
    [InlineData("Nora 4242.4242.4242.4242 Payer", "Nora ****.****.****.4242 Payer")]
    [InlineData("Card 4242  4242 / 4242-4242", "Card ****  **** / ****-4242")]
    [InlineData("4242\u20134242\u20134242\u20134242", "****\u2013****\u2013****\u20134242")]
    [InlineData("4242\u20114242\u20114242\u20114242", "****\u2011****\u2011****\u20114242")]
    [InlineData("4242\u200B4242\u200B4242\u200B4242", "****\u200B****\u200B****\u200B4242")]

    // Next to a date, which stays.
    [InlineData("4242 4242 4242 4242 2026-12-31", "**** **** **** 4242 2026-12-31")]
    [InlineData("2026-12-31 4242-4242-4242-4242", "2026-12-31 ****-****-****-4242")]
    [InlineData("12/31/2026 000123456789", "12/31/2026 ********6789")]
    [InlineData("000123456789, 2026-01-01 - 2026-12-31", "********6789, 2026-01-01 - 2026-12-31")]
    [InlineData("12-03-45 12345678", "**-**-** ****5678")]

    // What only looks like a date is a part of the number.
    [InlineData("4242-2026-12-31-4242-4242", "****-****-**-**-****-4242")]
    [InlineData("2026-13-45 2026-13-45", "****-**-** ****-13-45")]
    public void AnAccountOrCardNumber_KeepsOnlyItsLastFourDigits(string text, string kept)
    {
        Assert.True(AccountNumberMask.IsFound(text));
        Assert.Equal(kept, AccountNumberMask.Apply(text));
        Assert.Equal(kept, AccountNumberMask.ApplyToTitle(text));
        Assert.False(AccountNumberMask.IsFound(kept));
    }

    [Theory]
    [InlineData("INV-2026120001")]
    [InlineData("Invoice INV-20261222-0001")]
    [InlineData("INV-20261222-000123")]
    [InlineData("SO-2026120001, 2026-01-01 - 2026-12-31")]
    [InlineData("WO#20261222")]
    [InlineData("INV\u20112026120001")]
    [InlineData("CONTOSO-INV-2026120001")]
    public void ARecordNumberWithItsPrefix_StaysInATitleOnly(string title)
    {
        Assert.Equal(title, AccountNumberMask.ApplyToTitle(title));
        Assert.NotEqual(title, AccountNumberMask.Apply(title));
    }

    [Theory]
    [InlineData("ACCT-000123456789", "ACCT-********6789")]
    [InlineData("Account#12345678", "Account#****5678")]
    [InlineData("BankAcct-12345678", "BankAcct-****5678")]
    [InlineData("ACCT-NO-12345678", "ACCT-NO-****5678")]
    [InlineData("ACH-12345678", "ACH-****5678")]
    [InlineData("IBAN-12345678", "IBAN-****5678")]
    [InlineData("card#12345678", "card#****5678")]
    [InlineData("Routing-021000021", "Routing-*****0021")]
    [InlineData("ABA-021000021", "ABA-*****0021")]
    [InlineData("DE-89370400440532013000", "DE-****************3000")]
    [InlineData("NL91-ABNA-0417164300", "NL91-ABNA-******4300")]
    [InlineData("NL91 ABNA-0417164300", "NL91 ABNA-******4300")]
    [InlineData("INV-4242424242424242", "INV-************4242")]
    [InlineData("INV-4242 4242 4242 4242", "INV-**** **** **** 4242")]
    [InlineData("INV-2026120001 for ACCT-12345678", "INV-2026120001 for ACCT-****5678")]
    public void AnAccountOrCardNumberBehindAPrefix_IsMaskedInATitleToo(string title, string kept)
        => Assert.Equal(kept, AccountNumberMask.ApplyToTitle(title));

    [Fact]
    public void ALongTextOfDates_IsReadOnce()
    {
        // Every date is tied to the next, and the last one to a number: none is left out, and it doesn't take long.
        var text = string.Concat(Enumerable.Repeat("2026-12-31-", 20_000)) + "7";

        Assert.EndsWith("****-*2-31-7", AccountNumberMask.Apply(text), StringComparison.Ordinal);
    }
}
