using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Dispatch;
using CrestApps.OrchardCore.SensitiveData;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Transactions.FinancialDocuments;
using CrestApps.OrchardCore.WorkOrders;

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
    [InlineData("+17025550100")]
    [InlineData("Text +44 20 7946 0958 (evenings)")]
    [InlineData("Questions about your account? Call 702-555-0100.")]
    [InlineData("Thanks for your account. 702-555-0100 is our number.")]
    [InlineData("Call 702-555-0100 about your card")]
    [InlineData("The accounting office is at 702-555-0100")]
    [InlineData("The account ending in 1234, or card 5678")]
    [InlineData("Charge my card 1500.00 a month")]
    [InlineData("Invoice INV-1234-5678 on my card")]
    [InlineData("Order PO#1234-5678 on my card")]
    [InlineData("Card support 2026 - 2027")]
    [InlineData("Bank fees 2026 \u2013 2027")]
    [InlineData("Credit line 01/2026 - 12/2026")]
    [InlineData("Card 12/2026")]
    [InlineData("Support 2026-01 - 2026-12")]
    [InlineData("Bank fees 2026-12-31 - 01/2027")]
    [InlineData("Monthly ACH debit 25000")]
    [InlineData("Credit: 1500")]
    [InlineData("Credit 25000 a month")]
    [InlineData("+442079460958")]
    [InlineData("+86 138 1234 1078 2026-12-31")]
    [InlineData("+49 1512 3456789")]
    [InlineData("+4915123456789")]
    [InlineData("CS10 Math 2026 2027")]
    [InlineData("FY26 2027 2028 plan")]
    [InlineData("CS10 Math 2026 2027 room")]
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

    [InlineData("4242 4242 4242 4242 12/2026", "**** **** **** **** **/2026")]
    [InlineData("4242 4242 2026 - 2027", "**** **** **** - 2027")]

    // An IBAN in groups, which holds letters too.
    [InlineData("NL91 ABNA 0417 1643 00", "NL** ABNA **** **43 00")]
    [InlineData("Pay to nl91-abna-0417-1643-00 now", "Pay to nl**-abna-****-**43-00 now")]
    [InlineData("NL91ABNA0417164300", "NL**ABNA******4300")]
    [InlineData("GB29 NWBK 6016 1331 9268 19", "GB** NWBK **** **** **68 19")]
    [InlineData("BE68 5390 0754 7034 paid from here", "BE** **** **** 7034 paid from here")]
    [InlineData("FY26 NL91 ABNA 0417 1643 00", "FY26 NL** ABNA **** **43 00")]

    // Mistyped, but as long as the country's.
    [InlineData("NL91 ABNA 0417 1643 01", "NL** ABNA **** **43 01")]
    [InlineData("Pay to NL19 ABNA 0417 1643 00 paid", "Pay to NL** ABNA **** **43 00 paid")]
    [InlineData("BE10 2026 2027 NL91 ABNA 0417 1643 00", "BE** **** **27 NL** ABNA **** **43 00")]
    [InlineData("BE10 2026 2027 NL19 ABNA 0417 1643 00", "BE** **** **27 NL** ABNA **** **43 00")]
    [InlineData("BE10 2026 2027 BE68 5390 FR76 A1B2 C3D4 E5F6 G7H8 account", "BE** **** **27 BE** **** FR** A*B* C*D* E5F6 G7H8 account")]
    [InlineData("NL91 ABNA 0417 1643 00 or GB29 NWBK 6016 1331 9268 19", "NL** ABNA **** **43 00 or GB** NWBK **** **** **68 19")]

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
    [InlineData("routing 021 000 021, account 1234 5678", "routing *** **0 021, account **** 5678")]
    [InlineData("Acct. no. 1234 5678", "Acct. no. **** 5678")]
    [InlineData("My account number at Contoso is 1234-5678", "My account number at Contoso is ****-5678")]
    [InlineData("1234 5678 is my bank account", "**** 5678 is my bank account")]
    [InlineData("Use A/C 1234 5678", "Use A/C **** 5678")]
    [InlineData("1234 5678 A/C", "**** 5678 A/C")]
    [InlineData("account number 12345", "account number *2345")]
    [InlineData("Account number. 021 000 021", "Account number. *** **0 021")]
    [InlineData("debit card 12345678", "debit card ****5678")]
    [InlineData("debit 1234 567", "debit ***4 567")]
    [InlineData("debit number 12345", "debit number *2345")]
    [InlineData("account a 1234 5678", "account a **** 5678")]
    [InlineData("Sort code 12-34-56", "Sort code **-34-56")]
    [InlineData("IBAN: 1234 567", "IBAN: ***4 567")]

    // Mistyped, but the word says what it is.
    [InlineData("My IBAN is NL91 ABNA 0417 1643 01", "My IBAN is NL** ABNA **** **43 01")]

    // The end of a name is no prefix: only a dash or a number sign makes it one.
    [InlineData("Account at Santander SA 1234 5678", "Account at Santander SA **** 5678")]
    [InlineData("Account at Contoso AS, SA 1234-5678", "Account at Contoso AS, SA ****-5678")]
    [InlineData("Invoice 1234-5678 on my card", "Invoice ****-5678 on my card")]
    [InlineData("My account phone 702-555-0100, account 702-555-0100", "My account phone 702-555-0100, account ***-***-0100")]
    public void DigitsInGroupsNearAWordForAnAccount_AreMasked(string text, string kept)
    {
        Assert.True(AccountNumberMask.IsFound(text));
        Assert.Equal(kept, AccountNumberMask.Apply(text));
        Assert.Equal(kept, AccountNumberMask.ApplyToTitle(text));
    }

    [Theory]
    [InlineData("account +17025550100", "account +*******0100")]
    [InlineData("account +4915123456789", "account +*********6789")]
    [InlineData("+49151234567890", "+**********7890")]
    [InlineData("routing: +021000021", "routing: +*****0021")]
    [InlineData("+4242424242424242", "+************4242")]
    [InlineData("+378282246310005", "+***********0005")]
    [InlineData("+1 702 555 0100 12345678", "+* *** *** **** ****5678")]
    [InlineData("X+17025550100", "X+*******0100")]
    [InlineData("Call 7025550100", "Call ******0100")]
    [InlineData("+424242424242,4242", "+************,4242")]
    [InlineData("+4222222222222", "+*********2222")]
    [InlineData("+4242 4242 4242 423", "+**** **** ***2 423")]
    [InlineData("+378 2822 4631 0005 2026-12-31", "+*** **** **** 0005 2026-12-31")]
    public void APlusSign_LetsOnlyAPhoneNumberThrough(string text, string kept)
        => Assert.Equal(kept, AccountNumberMask.Apply(text));

    [Fact]
    public void AFieldThatNeedsNoNumber_CountsAPhoneNumberToo()
    {
        Assert.True(AccountNumberMask.HasDigits("+17025550100", inARow: 5, inGroups: 8));
        Assert.True(AccountNumberMask.HasDigits("1234 5678", inARow: 5, inGroups: 8));
        Assert.False(AccountNumberMask.HasDigits("Since 2026-12-31, 1234", inARow: 5, inGroups: 8));
    }

    [Theory]
    [InlineData("INV-2026120001")]
    [InlineData("PO-2026120001")]
    [InlineData("2026/INV-2026120001")]
    [InlineData("Invoice INV-20261222-0001")]
    [InlineData("INV-20261222-000123")]
    [InlineData("SO-2026120001, 2026-01-01 - 2026-12-31")]
    [InlineData("WO#20261222")]
    [InlineData("INV\u20112026120001")]
    [InlineData("CONTOSO-INV-2026120001")]

    // The number and the name of an agreement or a work order, whose name starts with a date.
    [InlineData("SA-00012 2026 - 2027 Support")]
    [InlineData("SA-00012 01/2026 - 12/2026")]
    [InlineData("SA-00012 2026 \u2013 2027, 24/7 support")]
    [InlineData("WO-000123 2026 - 2027 Roof repair")]
    [InlineData("WO-2026120001 2026-01-01 - 2026-12-31 Roof repair")]
    [InlineData("WO-2026120001 2026 - 2027 Roof repair")]
    [InlineData("WO-2026120001 12/2026")]
    public void ARecordNumberWithItsPrefix_StaysInATitleOnly(string title)
    {
        Assert.Equal(title, AccountNumberMask.ApplyToTitle(title));
        Assert.NotEqual(title, AccountNumberMask.Apply(title));
    }

    [Theory]
    [InlineData(AgreementsConstants.NumberPrefix)]
    [InlineData(DispatchConstants.VisitNumberPrefix)]
    [InlineData(SkillsConstants.DefaultCertificateNumberPrefix)]
    [InlineData(WorkOrdersConstants.NumberPrefix)]
    [InlineData(AssetNumbers.Prefix)]

    // Tickets, estimates, purchase orders and returns.
    [InlineData("T-")]
    [InlineData("EST-")]
    [InlineData("PO-")]
    [InlineData("RMA-")]
    public void TheNumbersOurModulesGive_StayInATitle(string prefix)
        => Assert.Equal($"Contoso {prefix}2026120001", AccountNumberMask.ApplyToTitle($"Contoso {prefix}2026120001"));

    [Theory]
    [InlineData(FinancialDocumentKind.Receipt)]
    [InlineData(FinancialDocumentKind.Invoice)]
    [InlineData(FinancialDocumentKind.CreditNote)]
    [InlineData(FinancialDocumentKind.RefundDocument)]
    public void TheNumbersOfFinancialDocuments_StayInATitle(FinancialDocumentKind kind)
    {
        var pattern = FinancialDocumentSeries.GetDefaultFormat(kind).Pattern;
        var number = pattern[..pattern.IndexOf('{', StringComparison.Ordinal)] + "2026120001";

        Assert.Equal(number, AccountNumberMask.ApplyToTitle(number));
    }

    [Theory]
    [InlineData("ACCT-000123456789", "ACCT-********6789")]
    [InlineData("Account#12345678", "Account#****5678")]
    [InlineData("BankAcct-12345678", "BankAcct-****5678")]
    [InlineData("Rent A/C-123456789012", "Rent A/C-********9012")]
    [InlineData("Rent A/C#12345678", "Rent A/C#****5678")]
    [InlineData("Account/INV-12345678", "Account/INV-****5678")]
    [InlineData("Chase-123456789012", "Chase-********9012")]
    [InlineData("Konto-12345678", "Konto-****5678")]
    [InlineData("N/A-12345678", "N/A-****5678")]
    [InlineData("Plan-B-A-12345678", "Plan-B-A-****5678")]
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
    [InlineData("INV-4242 4242 4242 4242 12/2026", "INV-**** **** **** **** **/2026")]
    [InlineData("INV-4242-4242-2026 - 2027", "INV-****-****-**** - 2027")]
    [InlineData("SA-00012 2026 - 2027 4242 4242", "SA-***** **** - **** **** 4242")]
    [InlineData("INV-2026120001 for ACCT-12345678", "INV-2026120001 for ACCT-****5678")]
    public void AnAccountOrCardNumberBehindAPrefix_IsMaskedInATitleToo(string title, string kept)
        => Assert.Equal(kept, AccountNumberMask.ApplyToTitle(title));

    [Theory]
    [InlineData("Pay to NL91ABNA0417164300", true)]
    [InlineData("nl91-abna-0417-1643-00", true)]
    [InlineData("BE68 5390 0754 7034 paid", true)]

    // A wrong check digit, a length its country doesn't use, and a country without IBANs.
    [InlineData("NL91ABNA0417164301", false)]
    [InlineData("BE68539007547034BE685390", false)]
    [InlineData("CS10 Math 2026 2027", false)]
    [InlineData("INV-2026120001", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void AnIban_IsKnownByItsLengthAndCheckDigits(string text, bool found)
        => Assert.Equal(found, AccountNumberMask.HasIban(text));

    [Fact]
    public void ATextThatIsTooLong_IsCutWithoutShowingTheNumberAtTheCut()
    {
        var before = new string('a', 1_990);

        var kept = AccountNumberMask.Apply(before + " 4242 4242 4242 4242 " + new string('b', 5_000), maxLength: 2_000);

        Assert.Equal(before + " **** ****", kept);
        Assert.Equal("4242", AccountNumberMask.Apply("4242", maxLength: 2_000));
        Assert.Null(AccountNumberMask.Apply(null, maxLength: 2_000));
    }

    [Theory]
    [InlineData("NL91ABNA0417164300 a ")]
    [InlineData("NL91 ABNA 0417 1643 01 a ")]
    [InlineData("1234 5678 +4915123456789 ")]
    [InlineData("SA-00012 2026 - 2027 ")]
    public async Task ALongText_IsReadInReasonableTime(string part)
    {
        // Four million characters, the most a form accepts by default. Read once it takes a second; looking through every IBAN
        // for every number took half a minute.
        var text = string.Concat(Enumerable.Repeat(part, 4_000_000 / part.Length));

        var kept = await Task.Run(() => AccountNumberMask.ApplyToTitle(text), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(text.Length, kept.Length);
    }

    [Fact]
    public void ALongTextOfDates_IsReadOnce()
    {
        // Every date is tied to the next, and the last one to a number: none is left out, and it doesn't take long.
        var text = string.Concat(Enumerable.Repeat("2026-12-31-", 20_000)) + "7";

        Assert.EndsWith("****-*2-31-7", AccountNumberMask.Apply(text), StringComparison.Ordinal);
    }
}
