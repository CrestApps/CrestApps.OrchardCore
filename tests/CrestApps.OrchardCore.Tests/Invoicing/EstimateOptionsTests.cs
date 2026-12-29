using System.Text.Json;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Signatures.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// The options of an estimate: the customer chooses them, the evidence of the acceptance keeps the SHA-256 of the document
/// with their choice, and the document the customer reads holds no cost.
/// </summary>
public sealed class EstimateOptionsTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);

    [Fact]
    public async Task Accept_KeepsTheHashOfTheDocument_WithTheOptionsChosen()
    {
        // Arrange: the quote is sent, then accepted with the option left out chosen and the chosen one left out.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, EstimateQuoteTests.Kit.Quote());
        await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Act
        var accepted = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest
        {
            Name = "Pat Doe",
            IpAddress = "203.0.113.9",
            Today = _today,
            SelectedOptionIds = ["opt-out"],
        }, TestContext.Current.CancellationToken));
        var stored = await harness.InScopeAsync(services => services.GetRequiredService<IEstimateManager>().FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken).AsTask());

        // Assert
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        var evidence = stored.AcceptanceEvidence;
        Assert.Equal(("Pat Doe", InvoicingTestHarness.Now), (evidence.SignerName, evidence.SignedUtc));
        Assert.Equal(AssentHashing.Sha256(evidence.DocumentText), evidence.DocumentSha256);

        // 2 x 100 and the option chosen (50); the option the customer left out (30) is not in it.
        Assert.Equal(250m, stored.Totals.Total);

        // The text kept is the one with the options as the customer chose them.
        var document = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceDocumentBuilder>().BuildAsync(estimate, TestContext.Current.CancellationToken));
        Assert.NotEqual(AssentHashing.Sha256(EstimateAcceptanceText.Write(estimate, document)), evidence.DocumentSha256);
        Assert.Contains("250", evidence.DocumentText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CustomersDocument_NoCost()
    {
        // Arrange: a line costing 37.13, an approval that mentions the margin, and a note for staff.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = EstimateQuoteTests.Kit.Quote();
        estimate.ItemId = "est-1";
        estimate.Lines[0].EstimateOptions = new EstimateLineOptions { UnitCost = 37.13m, RateCardId = "card-secret" };
        estimate.InternalNote = "Staff only";
        estimate.MarginApproval = new EstimateMarginApproval { Reasons = ["The margin is 12%."] };
        estimate.History.Add(new DocumentEvent { Id = "h1", Kind = DocumentEventKinds.Submitted, Message = "Submitted for approval. The margin is 12%." });

        // Act
        var document = await harness.InScopeAsync(services => services.GetRequiredService<IInvoiceDocumentBuilder>().BuildAsync(estimate, TestContext.Current.CancellationToken));
        var page = JsonSerializer.Serialize(document);

        // Assert
        Assert.DoesNotContain("37.13", page, StringComparison.Ordinal);
        Assert.DoesNotContain("card-secret", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Staff only", page, StringComparison.Ordinal);
        Assert.DoesNotContain("The margin is", page, StringComparison.Ordinal);
    }

    [Fact]
    public void PublicPage_GetsNothingStaffKeepForThemselves()
    {
        // Arrange: a line costing 37.13, an approval that mentions the margin, and a note for staff.
        var estimate = EstimateQuoteTests.Kit.Quote();
        estimate.Lines[0].EstimateOptions = new EstimateLineOptions { UnitCost = 37.13m, RateCardId = "card-secret" };
        estimate.InternalNote = "Staff only";
        estimate.MarginApproval = new EstimateMarginApproval { Reasons = ["The margin is 12%."] };
        estimate.History.Add(new DocumentEvent { Id = "h1", Kind = DocumentEventKinds.Submitted, Message = "The margin is 12%." });

        // Act
        var copy = EstimatePublicCopy.ForCustomer(estimate);
        var page = System.Text.Json.JsonSerializer.Serialize(copy);

        // Assert
        Assert.DoesNotContain("37.13", page, StringComparison.Ordinal);
        Assert.DoesNotContain("card-secret", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Staff only", page, StringComparison.Ordinal);
        Assert.DoesNotContain("The margin is", page, StringComparison.Ordinal);
        Assert.Equal(estimate.Lines.Count, copy.Lines.Count);
    }

    [Fact]
    public async Task ChoosingOptions_ChangesTheTotals_OnlyWhileTheEstimateCanBeAnswered()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, EstimateQuoteTests.Kit.Quote());
        await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        // Act: both options, then the section left out too, then after the estimate is declined.
        var both = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.ChooseOptionsAsync(estimate.ItemId, ["opt-out", "opt-in"], _today, TestContext.Current.CancellationToken));
        var withSection = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.ChooseOptionsAsync(estimate.ItemId, ["opt-out", "opt-in", "extras"], _today, TestContext.Current.CancellationToken));
        await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.DeclineAsync(estimate.ItemId, null, TestContext.Current.CancellationToken));
        var late = await EstimateQuoteTests.Kit.RunAsync(harness, commands => commands.ChooseOptionsAsync(estimate.ItemId, [], _today, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(280m, both.Estimate.Totals.Total);
        Assert.Equal(780m, withSection.Estimate.Totals.Total);
        Assert.False(late.Succeeded);
    }
}
