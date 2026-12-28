using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// What the billing review billed of an agreement in the agreement's profitability: each item once beside the
/// agreement's own charges, and only while its invoice stands.
/// </summary>
public sealed class AgreementBillableItemsProfitabilityTests
{
    private static readonly DateOnly _from = new(2026, 11, 1);
    private static readonly DateOnly _through = new(2026, 11, 30);
    private static readonly BillingReviewer _reviewer = new("user-1", "Rita Reviewer");

    [Fact]
    public async Task APostedItem_CountsOnce_BesideTheAgreementsOwnCharges()
    {
        // Arrange (300 billed by Agreement Billing, and 2 hours at 100 from the billing review)
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync(item => item.Additions = [Line(price: 300m)]);
        await AddItemAsync(kit, agreement.ItemId, 2m, 100m);

        // Act
        var approved = await ProfitabilityAsync(kit, agreement.ItemId);
        var invoiceId = await PostAsync(kit);
        var draft = await ProfitabilityAsync(kit, agreement.ItemId);
        await IssueAsync(kit, invoiceId);
        var issued = await ProfitabilityAsync(kit, agreement.ItemId);
        var december = await ProfitabilityAsync(kit, agreement.ItemId, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

        // Assert
        Assert.Equal((300m, 300m, 500m, 0m), (approved.Revenue, draft.Revenue, issued.Revenue, december.Revenue));
        Assert.Equal(200m, issued.RevenueByKind[nameof(DocumentLineKind.Time)]);
    }

    [Fact]
    public async Task ACredit_IsTakenOff_InPartOrWhole()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync();
        await AddItemAsync(kit, agreement.ItemId, 2m, 100m);
        var invoiceId = await PostAsync(kit);
        await IssueAsync(kit, invoiceId);
        var lineId = Assert.Single((await kit.Harness.FindInvoiceAsync(invoiceId)).Lines).Id;

        // Act
        var part = await CreditAsync(kit, invoiceId, lineId, 50m);
        var drafted = await ProfitabilityAsync(kit, agreement.ItemId);
        await kit.IssueCreditNoteAsync(part);
        var partly = await ProfitabilityAsync(kit, agreement.ItemId);
        await kit.IssueCreditNoteAsync(await CreditAsync(kit, invoiceId, lineId, 150m));
        var whole = await ProfitabilityAsync(kit, agreement.ItemId);

        // Assert
        Assert.Equal((200m, 150m, 0m), (drafted.Revenue, partly.Revenue, whole.Revenue));
    }

    [Fact]
    public async Task AnItemOfAVoidedInvoice_OrTakenOffItsDraft_BringsNothingIn()
    {
        // Arrange
        await using var kit = await CreateAsync();
        var agreement = await kit.CreateAgreementAsync();
        var itemId = await AddItemAsync(kit, agreement.ItemId, 2m, 100m);

        // Act (taken off the draft, posted again, issued and voided)
        await PostAsync(kit);
        var reversal = await kit.RunAsync(services => services.GetRequiredService<IBillingReviewService>().ReverseAsync([itemId], "Billed by mistake", _reviewer, TestContext.Current.CancellationToken));
        var reversed = await ProfitabilityAsync(kit, agreement.ItemId);
        var invoiceId = await PostAsync(kit);
        await IssueAsync(kit, invoiceId);
        var issued = await ProfitabilityAsync(kit, agreement.ItemId);
        var voiding = await kit.Harness.RunAsync(commands => commands.VoidAsync(invoiceId, "Wrong", TestContext.Current.CancellationToken));
        var voided = await ProfitabilityAsync(kit, agreement.ItemId);

        // Assert
        Assert.True(reversal.Succeeded, string.Join(" ", reversal.Errors));
        Assert.True(voiding.Succeeded, string.Join(" ", voiding.Errors));
        Assert.Equal((0m, 200m, 0m), (reversed.Revenue, issued.Revenue, voided.Revenue));
    }

    [Fact]
    public async Task WithoutBillingReview_AddsNothing()
    {
        // Arrange
        await using var services = new ServiceCollection().BuildServiceProvider();
        var input = new AgreementProfitabilityInput { Currency = "USD", PeriodStart = _from, PeriodEnd = _through };

        // Act
        await new AgreementBillableItemsProfitabilitySource(Mock.Of<ICreditNoteStore>(), services)
            .ContributeAsync(new Agreement { ItemId = "agreement" }, input, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(input.Revenue);
    }

    private static Task<string> AddItemAsync(AgreementBillingKit kit, string agreementId, decimal quantity, decimal price)
        => kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IBillableItemManager>();
            var item = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            item.Party = new PartyRef(PartyKinds.Account, AccountId);
            item.PartyName = "Fabrikam Ltd.";
            item.Kind = DocumentLineKind.Time;
            item.Date = new DateOnly(2026, 11, 10);
            item.Description = "Support";
            item.Quantity = quantity;
            item.UnitCost = price;
            item.Currency = "USD";
            item.AgreementId = agreementId;
            await manager.CreateAsync(item, TestContext.Current.CancellationToken);
            var approved = await services.GetRequiredService<IBillingReviewService>().ApproveAsync([item.ItemId], _reviewer, TestContext.Current.CancellationToken);

            Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));

            return item.ItemId;
        });

    private static async Task<string> PostAsync(AgreementBillingKit kit)
    {
        var posted = await kit.RunAsync(services => services.GetRequiredService<IBillingReviewService>().PostAsync(new BillingPostRequest { CutOffDate = _through, Reviewer = _reviewer }, TestContext.Current.CancellationToken));

        Assert.True(posted.Succeeded, string.Join(" ", posted.Errors));

        return Assert.Single(posted.Invoices).InvoiceId;
    }

    private static async Task IssueAsync(AgreementBillingKit kit, string invoiceId)
    {
        var issued = await kit.Harness.RunAsync(commands => commands.IssueAsync(invoiceId, TestContext.Current.CancellationToken));

        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
    }

    private static async Task<string> CreditAsync(AgreementBillingKit kit, string invoiceId, string lineId, decimal amount)
    {
        var drafted = await kit.RunAsync(services => services.GetRequiredService<ICreditNoteCommandService>()
            .CreateDraftAsync(invoiceId, new Dictionary<string, decimal> { [lineId] = amount }, "Goodwill", cancellationToken: TestContext.Current.CancellationToken));

        Assert.True(drafted.Succeeded, string.Join(" ", drafted.Errors));

        return drafted.CreditNote.ItemId;
    }

    private static Task<AgreementProfitability> ProfitabilityAsync(AgreementBillingKit kit, string agreementId, DateOnly? from = null, DateOnly? through = null)
        => kit.RunAsync(services => services.GetRequiredService<AgreementProfitabilityService>().GetAsync(agreementId, from ?? _from, through ?? _through, TestContext.Current.CancellationToken));
}
