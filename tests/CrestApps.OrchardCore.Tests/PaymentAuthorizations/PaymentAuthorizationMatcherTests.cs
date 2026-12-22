using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Tests.PaymentAuthorizations;

/// <summary>
/// Whether an authorization covers a charge: every rule must agree, and what is missing or unknown says no.
/// </summary>
public sealed class PaymentAuthorizationMatcherTests
{
    private static readonly DateOnly _today = new(2026, 12, 16);
    private static readonly PartyRef _payer = new("Account", "contoso");
    private static readonly RecordRef _agreement = new("Agreement", "a1");

    public static TheoryData<string> Refusals => new()
    {
        "other payer id", "other payer kind", "no payer", "other rail", "no rail", "other method", "no method", "method in another case",
        "higher amount", "zero amount", "negative amount", "other currency", "no currency", "other record", "other kind of record", "no record",
        "pending", "revoked", "expired", "cancelled", "past the last day", "before the first day",
    };

    [Fact]
    public void AChargeWithinEveryLimit_IsCovered_OnTheFirstAndTheLastDay()
    {
        // Arrange
        var authorization = Create();

        // Act and assert
        Assert.True(PaymentAuthorizationMatcher.Covers(authorization, Charge(), _today));
        Assert.True(PaymentAuthorizationMatcher.Covers(authorization, Charge(), authorization.Scope.StartDate));
        Assert.True(PaymentAuthorizationMatcher.Covers(authorization, Charge(), authorization.Scope.EndDate.Value));
    }

    [Theory]
    [MemberData(nameof(Refusals))]
    public void AChargeOutsideOneLimit_IsNotCovered(string reason)
    {
        // Arrange
        var authorization = Create();
        var charge = Charge();

        switch (reason)
        {
            case "other payer id": charge.Payer = new PartyRef("Account", "fabrikam"); break;
            case "other payer kind": charge.Payer = new PartyRef("User", "contoso"); break;
            case "no payer": charge.Payer = default; break;
            case "other rail": charge.Rail = PaymentAuthorizationsConstants.Rails.Card; break;
            case "no rail": charge.Rail = null; break;
            case "other method": charge.MethodReference = "pm_2"; break;
            case "no method": charge.MethodReference = null; break;
            case "method in another case": charge.MethodReference = "PM_1"; break;
            case "higher amount": charge.Amount = 100.01m; break;
            case "zero amount": charge.Amount = 0; break;
            case "negative amount": charge.Amount = -1; break;
            case "other currency": charge.Currency = "CAD"; break;
            case "no currency": charge.Currency = null; break;
            case "other record": charge.Sources = [new RecordRef("Agreement", "a2")]; break;
            case "other kind of record": charge.Sources = [new RecordRef("Order", "a1")]; break;
            case "no record": charge.Sources = null; break;
            case "pending": authorization.Status = PaymentAuthorizationStatus.Pending; break;
            case "revoked": authorization.Status = PaymentAuthorizationStatus.Revoked; break;
            case "expired": authorization.Status = PaymentAuthorizationStatus.Expired; break;
            case "cancelled": authorization.Status = PaymentAuthorizationStatus.Cancelled; break;
            case "past the last day": authorization.Scope.EndDate = _today.AddDays(-1); break;
            case "before the first day": authorization.Scope.StartDate = _today.AddDays(1); break;
            default: throw new InvalidOperationException(reason);
        }

        // Act and assert
        Assert.False(PaymentAuthorizationMatcher.Covers(authorization, charge, _today));
    }

    [Fact]
    public void AWiderScope_CoversAnyRecordOfItsKind_OrAnythingOwed()
    {
        // Arrange
        var anyAgreement = Create();
        anyAgreement.Scope.SourceScope = PaymentAuthorizationSourceScope.Kind;
        anyAgreement.Scope.Source = default;
        anyAgreement.Scope.SourceKind = "Agreement";
        var anything = Create();
        anything.Scope.SourceScope = PaymentAuthorizationSourceScope.Any;
        anything.Scope.Source = default;

        var invoiceOfAgreement = Charge(new RecordRef("Invoice", "i1"), new RecordRef("Agreement", "a9"));
        var invoice = Charge(new RecordRef("Invoice", "i1"));

        // Act and assert
        Assert.True(PaymentAuthorizationMatcher.Covers(anyAgreement, invoiceOfAgreement, _today));
        Assert.False(PaymentAuthorizationMatcher.Covers(anyAgreement, invoice, _today));
        Assert.True(PaymentAuthorizationMatcher.Covers(anything, invoice, _today));
        Assert.True(PaymentAuthorizationMatcher.Covers(anything, Charge(sources: []), _today));
    }

    [Theory]
    [InlineData(PaymentAuthorizationFrequency.Weekly, "2026-12-14", "2026-12-20")]
    [InlineData(PaymentAuthorizationFrequency.EveryTwoWeeks, "2026-12-07", "2026-12-20")]
    [InlineData(PaymentAuthorizationFrequency.Monthly, "2026-12-01", "2026-12-31")]
    [InlineData(PaymentAuthorizationFrequency.Quarterly, "2026-10-01", "2026-12-31")]
    [InlineData(PaymentAuthorizationFrequency.Yearly, "2026-01-01", "2026-12-31")]
    [InlineData(PaymentAuthorizationFrequency.Once, "0001-01-01", "9999-12-31")]
    [InlineData((PaymentAuthorizationFrequency)99, "0001-01-01", "9999-12-31")]
    public void ThePeriod_FollowsTheCalendar(PaymentAuthorizationFrequency frequency, string from, string to)
    {
        // Arrange: Wednesday December 16; the two weeks count from the week of the first day, Tuesday December 8.
        var scope = new PaymentAuthorizationScope { Frequency = frequency, StartDate = new DateOnly(2026, 12, 8) };

        // Act
        var period = PaymentAuthorizationMatcher.GetPeriod(scope, _today);

        // Assert
        Assert.Equal((DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture), DateOnly.Parse(to, System.Globalization.CultureInfo.InvariantCulture)), period.Value);
    }

    [Theory]
    [InlineData(PaymentAuthorizationFrequency.Monthly, 3, 3)]
    [InlineData(PaymentAuthorizationFrequency.Monthly, 0, 1)]
    [InlineData(PaymentAuthorizationFrequency.Once, 3, 1)]
    [InlineData((PaymentAuthorizationFrequency)99, 3, 1)]
    public void ASingleOrUnknownFrequency_AllowsOneCharge(PaymentAuthorizationFrequency frequency, int asked, int allowed)
        => Assert.Equal(allowed, PaymentAuthorizationMatcher.GetMaxCharges(new PaymentAuthorizationScope { Frequency = frequency, MaxChargesPerPeriod = asked }));

    [Fact]
    public void AsNeeded_HasNoPeriod()
        => Assert.Null(PaymentAuthorizationMatcher.GetPeriod(new PaymentAuthorizationScope { Frequency = PaymentAuthorizationFrequency.AsNeeded }, _today));

    [Fact]
    public void TheNarrowestAuthorization_ComesFirst()
    {
        // Arrange
        var anything = Create();
        anything.ItemId = "anything";
        anything.Scope.SourceScope = PaymentAuthorizationSourceScope.Any;
        var large = Create();
        large.ItemId = "large";
        large.Scope.MaxAmount = 500;
        var small = Create();
        small.ItemId = "small";

        // Act
        var order = PaymentAuthorizationMatcher.InOrder([anything, large, small]).Select(authorization => authorization.ItemId);

        // Assert
        Assert.Equal("small,large,anything", string.Join(',', order));
    }

    private static PaymentAuthorization Create()
        => new()
        {
            ItemId = "p1",
            Payer = _payer,
            Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
            MethodReference = "pm_1",
            Status = PaymentAuthorizationStatus.Active,
            Scope = new PaymentAuthorizationScope
            {
                SourceScope = PaymentAuthorizationSourceScope.Record,
                Source = _agreement,
                MaxAmount = 100,
                Currency = "USD",
                Frequency = PaymentAuthorizationFrequency.Monthly,
                StartDate = new DateOnly(2026, 12, 1),
                EndDate = new DateOnly(2027, 11, 30),
            },
        };

    private static PaymentAuthorizationQuery Charge(params RecordRef[] sources)
        => new()
        {
            Payer = _payer,
            Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
            MethodReference = "pm_1",
            Amount = 100,
            Currency = "USD",
            Sources = sources,
        };

    private static PaymentAuthorizationQuery Charge()
        => Charge(_agreement);
}
