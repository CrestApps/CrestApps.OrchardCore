using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;

namespace CrestApps.OrchardCore.Tests.Proposals;

/// <summary>
/// The terms of a proposal with their merge fields filled in, and its agreement in words. A field without a value stops the
/// proposal, since a contract with a blank in it must never be signed.
/// </summary>
public sealed class ProposalTermsRendererTests
{
    private static readonly ProposalSummary _summary = new(new PassThroughStringLocalizer<ProposalSummary>());

    [Fact]
    public async Task EveryMergeField_IsFilledIn()
    {
        // Arrange
        var (estimate, offer, agreement) = Create();
        estimate.Terms = string.Join("\n", ProposalMergeFields.Names.Select(name => $"{name}={{{{ {name} }}}}"));

        // Act
        var (text, error) = await RenderAsync(estimate, offer, agreement);

        // Assert
        Assert.Null(error);
        var values = text.Split('\n').Select(line => line.Split('=', 2)).ToDictionary(pair => pair[0], pair => pair[1]);
        Assert.Equal(ProposalMergeFields.Names.Length, values.Count);
        Assert.DoesNotContain(values.Values, string.IsNullOrWhiteSpace);
        Assert.Equal(("Fabrikam", "Pat Doe", "EST-1001"), (values["Client.Name"], values["Client.SignerName"], values["Proposal.Number"]));
        Assert.Contains("750", values["Plan.Price"], StringComparison.Ordinal);
        Assert.Contains("10 hours", values["Plan.IncludedHours"], StringComparison.Ordinal);
        Assert.Contains("120", values["Plan.OverageRate"], StringComparison.Ordinal);
        Assert.Contains("12 months", values["Term.Length"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{{ Client.Nmae }}", "Client.Nmae")]
    [InlineData("{{ client.name }}", "client.name")]
    [InlineData("{{ Site.Secret }}", "Site.Secret")]
    [InlineData("{{Plan.OverageRate}}", "Plan.OverageRate")]
    public async Task AFieldWithNothingToSay_StopsTheProposal_AndIsNamed(string terms, string field)
    {
        // Arrange: no price for the hours past the included ones.
        var (estimate, offer, agreement) = Create();
        agreement.Entitlements[0].OverageRate = null;
        estimate.Terms = "We agree: " + terms;

        // Act
        var (text, error) = await RenderAsync(estimate, offer, agreement);

        // Assert
        Assert.Null(text);
        Assert.Contains(field, error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TermsWithoutFields_StayAsTheyAre()
    {
        // Arrange
        var (estimate, offer, agreement) = Create();
        estimate.Terms = "Pay within 30 days.\n  <b>No refunds</b> & no returns.";

        // Act
        var (text, error) = await RenderAsync(estimate, offer, agreement);

        // Assert
        Assert.Equal((estimate.Terms, null), (text, error));
    }

    [Theory]
    [InlineData(true, false, 5, "raised by 5%")]
    [InlineData(true, false, 0, "at the same prices")]
    [InlineData(false, true, 5, "only when you sign that")]
    [InlineData(false, false, 5, "doesn't renew by itself")]
    public void TheClientReads_HowItRenewsAndHowTheyAreCharged(bool autoRenew, bool byProposal, int uplift, string expected)
    {
        // Arrange
        var (_, offer, agreement) = Create();
        agreement.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = autoRenew, ByProposal = byProposal, UpliftPercent = uplift };

        // Act
        var lines = _summary.Describe(agreement, offer, new AgreementBillingForecast(), new DateOnly(2026, 12, 1), AgreementCollectionMode.AutoPay, "Master services agreement");

        // Assert
        Assert.Contains(lines, line => line.Contains(expected, StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("charged to your default payment method", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("Master services agreement", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheClientReads_ThatTaxIsAddedToExtraHours_UnlessThePricesIncludeIt(bool pricesIncludeTax)
    {
        // Arrange
        var (_, offer, agreement) = Create();
        agreement.Entitlements[0].OverageRate = 120m;

        // Act
        var lines = _summary.Describe(agreement, offer, new AgreementBillingForecast(), new DateOnly(2026, 12, 1), AgreementCollectionMode.Manual, null, pricesIncludeTax: pricesIncludeTax);

        // Assert
        var line = Assert.Single(lines, line => line.Contains("each hour past that is", StringComparison.Ordinal));
        Assert.Equal(!pricesIncludeTax, line.EndsWith("; tax is added where it applies", StringComparison.Ordinal));
    }

    internal static (Estimate Estimate, ProposalOffer Offer, Agreement Agreement) Create()
        => (new Estimate
        {
            ItemId = "estimate-1",
            Number = "EST-1001",
            Currency = "USD",
            IssueDate = new DateOnly(2026, 12, 1),
            ExpiryDate = new DateOnly(2026, 12, 31),
            BillTo = new DocumentParty { Contact = new() { Name = "Fabrikam" } },
            Lines = [new DocumentLine { Id = "setup", Name = "Setup", Quantity = 1m, UnitPrice = 500m, Net = 500m, Total = 500m }],
            Totals = new DocumentTotals { Total = 500m },
            RecurringTotals = [new EstimateRecurringTotal { Frequency = EstimateRecurringFrequency.Month, Total = 750m }],
        },
        new ProposalOffer
        {
            Signer = new ProposalSigner { Name = "Pat Doe", Email = "pat@example.com" },
            SectionId = "services",
            AgreementId = "agreement-1",
            AgreementJson = """{"Name":"Managed services"}""",
            TermMonths = 12,
            FirstInvoiceTotal = 500m,
        },
        new Agreement
        {
            Name = "Managed services",
            Currency = "USD",
            Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Period = EntitlementPeriod.Month, Amount = 600m, OverageRate = 120m }],
            RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true },
        });

    private static Task<(string Text, string Error)> RenderAsync(Estimate estimate, ProposalOffer offer, Agreement agreement)
        => new ProposalTermsRenderer(LiquidTestClocks.In("Etc/UTC"), _summary, new EstimateAmountText(new PassThroughStringLocalizer<EstimateAmountText>()), new PassThroughStringLocalizer<ProposalTermsRenderer>()).RenderAsync(estimate, offer, agreement);
}
