using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.Services;

namespace CrestApps.OrchardCore.Tests.Proposals;

/// <summary>
/// The fingerprint ties the client's signature to what the agreement and the first invoice are made from: any other value
/// gives another one, and how a value is stored doesn't.
/// </summary>
public sealed class ProposalFingerprintTests
{
    public static TheoryData<string> Changes => [.. _changes.Keys];

    private static readonly Dictionary<string, Action<Estimate, ProposalOffer>> _changes = new(StringComparer.Ordinal)
    {
        ["price"] = (estimate, _) => estimate.Lines[0].UnitPrice = 499m,
        ["quantity"] = (estimate, _) => estimate.Lines[0].Quantity = 2m,
        ["line"] = (estimate, _) => estimate.Lines.Add(new DocumentLine { Id = "more", Name = "More" }),
        ["currency"] = (estimate, _) => estimate.Currency = "CAD",
        ["terms"] = (estimate, _) => estimate.Terms = "Something else.",
        ["expiry"] = (estimate, _) => estimate.ExpiryDate = new DateOnly(2027, 1, 31),
        ["deposit"] = (estimate, _) => estimate.DepositPercent = 50m,
        ["prepayment"] = (estimate, _) => estimate.PrepaymentCredits = [new EstimatePrepaymentCredit { InvoiceId = "audit", Amount = 100m }],
        ["agreement"] = (_, offer) => offer.AgreementJson = offer.AgreementJson.Replace("services", "service", StringComparison.Ordinal),
        ["start"] = (_, offer) => offer.StartDate = new DateOnly(2027, 1, 1),
        ["term"] = (_, offer) => offer.TermMonths = 24,
        ["renews"] = (_, offer) => offer.RenewsAgreementId = "other",
        ["waiver"] = (_, offer) => offer.WaiverDocumentId = null,
        ["issue"] = (_, offer) => offer.IssueFirstInvoice = true,
        ["charges"] = (_, offer) => offer.Charges[0].Last = 700m,
        ["first invoice"] = (_, offer) => offer.FirstInvoiceTotal = 400m,
    };

    [Theory]
    [MemberData(nameof(Changes))]
    public void AnyOtherValue_NoLongerMatches(string change)
    {
        // Arrange
        var (estimate, offer) = Create();

        // Act
        var before = ProposalFingerprint.Matches(estimate, offer);
        _changes[change](estimate, offer);

        // Assert
        Assert.True(before);
        Assert.False(ProposalFingerprint.Matches(estimate, offer));
    }

    [Fact]
    public void TheWayADecimalIsStored_ChangesNothing()
    {
        // Arrange
        var (estimate, offer) = Create();

        // Act: 500 and 500.0000 are one amount.
        estimate.Lines[0].UnitPrice = 500.0000m;
        offer.FirstInvoiceTotal = 500.00m;

        // Assert
        Assert.True(ProposalFingerprint.Matches(estimate, offer));
    }

    [Theory]
    [InlineData("Pat Doe services", "Erased services", true)]
    [InlineData("For Pat", "", true)]
    [InlineData("Pat's desk", "A desk", true)]
    [InlineData("Pat's hours", "Hours", true)]
    [InlineData("\"Name\":\"Pat Doe\"", "\"Name\":\"Erased\"", true)]
    [InlineData("750", "749", false)]
    [InlineData("600", "60", false)]
    [InlineData("USD", "CAD", false)]
    [InlineData("\"CollectionMode\":1", "\"CollectionMode\":0", false)]
    public void OnceAPersonWasErased_NamesMayDiffer_AndNothingThatWasAgreed(string from, string to, bool matches)
    {
        // Arrange
        var (estimate, offer) = Create();

        // Act
        offer.AgreementJson = offer.AgreementJson.Replace(from, to, StringComparison.Ordinal);
        var unmarked = ProposalFingerprint.Matches(estimate, offer);
        offer.AgreementErasedUtc = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);

        // Assert
        Assert.False(unmarked);
        Assert.Equal(matches, ProposalFingerprint.Matches(estimate, offer));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    [InlineData(3, 8)]
    [InlineData(8, 256)]
    [InlineData(9, 360)]
    [InlineData(500, 360)]
    public void AFailedConversion_WaitsLongerEachTime_AndNeverMoreThanSixHours(int attempts, int minutes)
        => Assert.Equal(TimeSpan.FromMinutes(minutes), ProposalConversionService.DelayAfter(attempts));

    private static (Estimate Estimate, ProposalOffer Offer) Create()
    {
        var (estimate, offer, _) = ProposalTermsRendererTests.Create();
        estimate.Terms = "Fabrikam pays.";
        offer.WaiverDocumentId = "msa";
        offer.AgreementJson = """{"Name":"Pat Doe services","Notes":"For Pat","Currency":"USD","Additions":[{"Id":"a","Description":"Pat's desk","UnitPrice":750}],"Entitlements":[{"Id":"h","Name":"Pat's hours","Amount":600}],"Properties":{"AgreementBillingTerms":{"CollectionMode":1},"PayerPart":{"Name":"Pat Doe"}}}""";
        offer.Charges = [new ProposalCharge { LineId = "a", Count = 13, First = 411.29m, Last = 338.71m, Total = 9000m }];
        ProposalFingerprint.Seal(estimate, offer);

        return (estimate, offer);
    }
}
