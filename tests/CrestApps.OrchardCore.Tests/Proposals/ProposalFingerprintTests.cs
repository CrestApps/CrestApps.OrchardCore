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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnotherChoiceOfAnOptionalLine_NoLongerMatches(bool isSelected)
    {
        // Arrange
        var (estimate, offer) = Create();
        estimate.Lines[0].EstimateOptions ??= new EstimateLineOptions();
        (estimate.Lines[0].EstimateOptions.Optional, estimate.Lines[0].EstimateOptions.Selected) = (true, isSelected);
        ProposalFingerprint.Seal(estimate, offer);

        // Act
        var before = ProposalFingerprint.Matches(estimate, offer);
        estimate.Lines[0].EstimateOptions.Selected = !isSelected;
        var flipped = ProposalFingerprint.Matches(estimate, offer);
        (estimate.Lines[0].EstimateOptions.Optional, estimate.Lines[0].EstimateOptions.Selected) = (false, isSelected);

        // Assert: nor when it is no longer optional.
        Assert.True(before);
        Assert.False(flipped);
        Assert.False(ProposalFingerprint.Matches(estimate, offer));
    }

    [Fact]
    public void AnOfferWithoutOptionalLines_ReadsAsItDidBeforeThereWereAny()
    {
        // Arrange
        var (estimate, offer) = Create();
        estimate.Lines[0].EstimateOptions ??= new EstimateLineOptions();

        // Assert: the offers sent before keep their fingerprint.
        Assert.DoesNotContain("choice", ProposalFingerprint.Write(estimate, offer), StringComparison.Ordinal);
        Assert.True(ProposalFingerprint.Matches(estimate, offer));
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
    [InlineData("\"PricePerVisit\":95", "\"PricePerVisit\":5", false)]
    [InlineData("FREQ=MONTHLY", "FREQ=YEARLY", false)]
    [InlineData("\"Premium\"", "\"Basic\"", false)]
    public void OnceAPersonWasErased_NamesMayDiffer_AndNothingThatWasAgreed(string from, string to, bool matches)
    {
        // Arrange
        var (estimate, offer) = Create();
        Assert.Contains(from, offer.AgreementJson, StringComparison.Ordinal);

        // Act
        (offer.Signer.Email, offer.Signer.Party) = (null, default);
        offer.AgreementJson = offer.AgreementJson.Replace(from, to, StringComparison.Ordinal);
        var unmarked = ProposalFingerprint.Matches(estimate, offer);
        offer.AgreementErasedUtc = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);

        // Assert
        Assert.False(unmarked);
        Assert.Equal(matches, ProposalFingerprint.Matches(estimate, offer));
    }

    [Fact]
    public void TheDateOfAnErasure_AloneTurnsNothingOff()
    {
        // Arrange: the signer is still in the offer, so nobody was erased from it.
        var (estimate, offer) = Create();

        // Act
        offer.AgreementErasedUtc = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
        var same = ProposalFingerprint.Matches(estimate, offer);
        offer.AgreementJson = offer.AgreementJson.Replace("Pat Doe services", "Other services", StringComparison.Ordinal);

        // Assert
        Assert.True(same);
        Assert.False(ProposalFingerprint.Matches(estimate, offer));
    }

    [Fact]
    public void WhereThePersonalDataIs_IsHeldToo()
    {
        // Arrange
        var (estimate, offer) = Create();

        // Act: a price is made to look like personal data.
        offer.AgreementPersonalPaths = [.. offer.AgreementPersonalPaths, "/WorkOrderAgreementTerms/PricePerVisit"];

        // Assert
        Assert.False(ProposalFingerprint.Matches(estimate, offer));
    }

    [Fact]
    public void AnErasure_TakesThePersonOut_AndLeavesTheTermsAsSigned()
    {
        // Arrange: the erasure would also have rewritten a term, as one that finds the name in it does.
        var (estimate, offer) = Create();
        var erased = offer.AgreementJson
            .Replace("Pat Doe services", "Erased services", StringComparison.Ordinal)
            .Replace("\"Name\":\"Pat Doe\"", "\"Name\":\"Erased\"", StringComparison.Ordinal)
            .Replace("\"Email\":\"pat@example.com\"", "\"Email\":null", StringComparison.Ordinal)
            .Replace("\"Premium\"", "\"Erased\"", StringComparison.Ordinal);

        // Act
        offer.AgreementJson = ProposalFingerprint.KeepTerms(offer, erased);
        offer.AgreementErasedUtc = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
        (offer.Signer.Email, offer.Signer.Party) = (null, default);

        // Assert
        Assert.DoesNotContain("Pat Doe", offer.AgreementJson, StringComparison.Ordinal);
        Assert.DoesNotContain("pat@example.com", offer.AgreementJson, StringComparison.Ordinal);
        Assert.Contains("Premium", offer.AgreementJson, StringComparison.Ordinal);
        Assert.True(ProposalFingerprint.Matches(estimate, offer));
    }

    [Fact]
    public void AnOfferFromBeforeThePlacesWereKept_StillMatches()
    {
        // Arrange: sealed by the first version, with the text it wrote.
        var (estimate, offer) = Create();
        offer.AgreementPersonalPaths = null;
        ProposalFingerprint.Seal(estimate, offer);

        // Act
        var same = ProposalFingerprint.Matches(estimate, offer);
        offer.TermMonths = 24;

        // Assert
        Assert.True(same);
        Assert.False(ProposalFingerprint.Matches(estimate, offer));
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
        offer.AgreementJson = """{"Name":"Pat Doe services","Notes":"For Pat","Currency":"USD","Additions":[{"Id":"a","Description":"Pat's desk","UnitPrice":750}],"Entitlements":[{"Id":"h","Name":"Pat's hours","Amount":600}],"Properties":{"AgreementBillingTerms":{"CollectionMode":1},"TicketAgreementTerms":{"Level":"Premium"},"WorkOrderAgreementTerms":{"Contact":{"Name":"Pat Doe","Email":"pat@example.com"},"Schedules":[{"Rule":"FREQ=MONTHLY"}],"PricePerVisit":95}}}""";
        offer.AgreementPersonalPaths = ["/WorkOrderAgreementTerms/Contact/Email", "/WorkOrderAgreementTerms/Contact/Name"];
        offer.Charges = [new ProposalCharge { LineId = "a", Count = 13, First = 411.29m, Last = 338.71m, Total = 9000m }];
        ProposalFingerprint.Seal(estimate, offer);

        return (estimate, offer);
    }
}
