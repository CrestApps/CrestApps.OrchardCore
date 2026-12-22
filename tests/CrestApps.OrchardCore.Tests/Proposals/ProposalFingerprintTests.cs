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
        offer.Fingerprint = ProposalFingerprint.Compute(estimate, offer);

        return (estimate, offer);
    }
}
