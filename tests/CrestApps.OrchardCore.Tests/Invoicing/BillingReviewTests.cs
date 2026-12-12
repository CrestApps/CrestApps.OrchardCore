using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// Billing review (WP13-T02, T03, plan M17): reviewers approve, adjust with a reason (before and after kept), mark
/// non-billable and defer billable items; posting puts the approved items up to the cut-off day on draft invoices, once;
/// a posted item is reversed before its invoice is issued, not after; and an agreement's overage total and the entries
/// time posting billed one by one never bill the same hour twice.
/// </summary>
public sealed class BillingReviewTests
{
    private static readonly PartyRef _account = new(PartyKinds.Account, "acc-1");
    private static readonly BillingReviewer _reviewer = new("user-1", "Rita Reviewer");

    [Fact]
    public async Task Adjust_RecordsBeforeAfter()
    {
        // Arrange: 2 hours at 100.00.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var item = await AddItemAsync(harness, "Support", 2m, 100m);

        // Act
        var result = await ReviewAsync(harness, review => review.AdjustAsync(item.ItemId, new BillableItemChange { Quantity = 1.5m, UnitPrice = 90m, Description = "Support, travel removed", Reason = "Travel is not billed" }, _reviewer, TestContext.Current.CancellationToken));
        var adjusted = await FindAsync(harness, item.ItemId);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        var adjustment = Assert.Single(adjusted.Adjustments);
        Assert.Equal((BillableReviewActions.Adjust, "Travel is not billed", "user-1", "Rita Reviewer"), (adjustment.Action, adjustment.Reason, adjustment.UserId, adjustment.UserName));
        Assert.Equal((2m, 100m, "Support"), (adjustment.Before.Quantity, adjustment.Before.UnitPrice, adjustment.Before.Description));
        Assert.Equal((1.5m, 90m, "Support, travel removed"), (adjustment.After.Quantity, adjustment.After.UnitPrice, adjustment.After.Description));
        Assert.Equal((1.5m, 90m, 135m), (adjusted.Quantity, adjusted.UnitPrice, adjusted.Amount));
    }

    [Fact]
    public async Task Adjust_WithoutReason_Refused()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var item = await AddItemAsync(harness, "Support", 2m, 100m);

        // Act
        var result = await ReviewAsync(harness, review => review.AdjustAsync(item.ItemId, new BillableItemChange { Quantity = 1m }, _reviewer, TestContext.Current.CancellationToken));
        var stored = await FindAsync(harness, item.ItemId);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(2m, stored.Quantity);
        Assert.Empty(stored.Adjustments);
    }

    [Fact]
    public async Task NonBillableAndDeferred_AreNotPosted_ApprovedAre()
    {
        // Arrange: three items on November 10.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var approved = await AddItemAsync(harness, "Approved work", 1m, 100m);
        var nonBillable = await AddItemAsync(harness, "Goodwill visit", 1m, 100m);
        var deferred = await AddItemAsync(harness, "Next month's work", 1m, 100m);
        await ReviewAsync(harness, review => review.ApproveAsync([approved.ItemId], _reviewer, TestContext.Current.CancellationToken));
        await ReviewAsync(harness, review => review.MarkNonBillableAsync([nonBillable.ItemId], "Goodwill", _reviewer, TestContext.Current.CancellationToken));
        await ReviewAsync(harness, review => review.DeferAsync([deferred.ItemId], new DateOnly(2026, 12, 1), "Bill with December", _reviewer, TestContext.Current.CancellationToken));

        // Act
        var posted = await PostAsync(harness, new DateOnly(2026, 11, 30));

        // Assert
        Assert.True(posted.Succeeded, string.Join(" ", posted.Errors));
        Assert.Equal([approved.ItemId], posted.PostedItemIds);
        Assert.Equal(BillableReviewState.NonBillable, (await FindAsync(harness, nonBillable.ItemId)).EffectiveReviewState);
        Assert.Equal(BillableReviewState.Deferred, (await FindAsync(harness, deferred.ItemId)).EffectiveReviewState);
        Assert.Equal(BillableReviewState.Posted, (await FindAsync(harness, approved.ItemId)).EffectiveReviewState);
    }

    [Fact]
    public async Task Post_CutOff_KeepsLaterItems_AndAppendsToTheSameDraft()
    {
        // Arrange: one item before the cut-off day, one after.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var early = await AddItemAsync(harness, "Early", 1m, 50m, new DateOnly(2026, 11, 5));
        var late = await AddItemAsync(harness, "Late", 1m, 70m, new DateOnly(2026, 11, 25));
        await ReviewAsync(harness, review => review.ApproveAsync([early.ItemId, late.ItemId], _reviewer, TestContext.Current.CancellationToken));

        // Act: posted up to November 20, then up to the end of the month.
        var first = await PostAsync(harness, new DateOnly(2026, 11, 20));
        var second = await PostAsync(harness, new DateOnly(2026, 11, 30));
        var invoice = await harness.FindInvoiceAsync(first.Invoices[0].InvoiceId);

        // Assert
        Assert.Equal([early.ItemId], first.PostedItemIds);
        Assert.Equal([late.ItemId], second.PostedItemIds);
        Assert.True(first.Invoices[0].Created);
        Assert.False(second.Invoices[0].Created);
        Assert.Equal(first.Invoices[0].InvoiceId, second.Invoices[0].InvoiceId);
        Assert.Equal(2, invoice.Lines.Count);
        Assert.Equal(120m, invoice.Totals.Subtotal);
    }

    [Fact]
    public async Task Post_Twice_PostsEachItemOnce()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var item = await AddItemAsync(harness, "Work", 3m, 100m);
        await ReviewAsync(harness, review => review.ApproveAsync([item.ItemId], _reviewer, TestContext.Current.CancellationToken));

        // Act
        var first = await PostAsync(harness, new DateOnly(2026, 11, 30));
        var second = await PostAsync(harness, new DateOnly(2026, 11, 30));
        var invoice = await harness.FindInvoiceAsync(first.Invoices[0].InvoiceId);

        // Assert
        Assert.Equal([item.ItemId], first.PostedItemIds);
        Assert.Empty(second.PostedItemIds);
        Assert.Single(invoice.Lines, line => line.SourceId == item.ItemId);
    }

    [Fact]
    public async Task Reverse_BeforeIssue_BackToApproved_AfterIssue_Refused()
    {
        // Arrange: two items posted onto one draft.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var first = await AddItemAsync(harness, "First", 1m, 100m);
        var second = await AddItemAsync(harness, "Second", 1m, 40m);
        await ReviewAsync(harness, review => review.ApproveAsync([first.ItemId, second.ItemId], _reviewer, TestContext.Current.CancellationToken));
        var posted = await PostAsync(harness, new DateOnly(2026, 11, 30));
        var invoiceId = posted.Invoices[0].InvoiceId;

        // Act: the first reversed while the invoice is a draft; the second after it is issued.
        var reversed = await ReviewAsync(harness, review => review.ReverseAsync([first.ItemId], "Billed by mistake", _reviewer, TestContext.Current.CancellationToken));
        var draft = await harness.FindInvoiceAsync(invoiceId);
        var issued = await harness.RunAsync(commands => commands.IssueAsync(invoiceId, TestContext.Current.CancellationToken));
        var refused = await ReviewAsync(harness, review => review.ReverseAsync([second.ItemId], "Too late", _reviewer, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(reversed.Succeeded, string.Join(" ", reversed.Errors));
        Assert.Equal(BillableReviewState.Approved, (await FindAsync(harness, first.ItemId)).EffectiveReviewState);
        Assert.Equal([second.ItemId], draft.Lines.Select(line => line.SourceId));
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        Assert.False(refused.Succeeded);
        Assert.Equal(BillableReviewState.Posted, (await FindAsync(harness, second.ItemId)).EffectiveReviewState);
    }

    [Fact]
    public async Task Overage_PerEntryAndPeriodTotal_OneHourBilledOnce()
    {
        // Arrange: an agreement's November overage of 2 hours posted as a total (Agreements Billing), and the same two
        // hours posted one entry at a time by time approval.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var total = await AddItemAsync(harness, "Overage November", 2m, 150m, new DateOnly(2026, 11, 30), item =>
        {
            item.Kind = DocumentLineKind.Time;
            item.SourceType = "Agreement";
            item.AgreementId = "agr-1";
            item.PeriodStart = new DateOnly(2026, 11, 1);
            item.PeriodEnd = new DateOnly(2026, 11, 30);
        });
        var entryA = await AddItemAsync(harness, "60 min on Nov 10", 1m, 150m, new DateOnly(2026, 11, 10), item =>
        {
            item.Kind = DocumentLineKind.Time;
            item.SourceType = "TimeEntry";
            item.AgreementId = "agr-1";
        });
        var entryB = await AddItemAsync(harness, "60 min on Nov 12", 1m, 150m, new DateOnly(2026, 11, 12), item =>
        {
            item.Kind = DocumentLineKind.Time;
            item.SourceType = "TimeEntry";
            item.AgreementId = "agr-1";
        });
        await ReviewAsync(harness, review => review.ApproveAsync([total.ItemId, entryA.ItemId, entryB.ItemId], _reviewer, TestContext.Current.CancellationToken));

        // Act
        var posted = await PostAsync(harness, new DateOnly(2026, 12, 1));
        var invoice = await harness.FindInvoiceAsync(posted.Invoices[0].InvoiceId);
        var superseded = await FindAsync(harness, total.ItemId);

        // Assert: two hours on the invoice, not four.
        Assert.Equal([total.ItemId], posted.SupersededItemIds);
        Assert.Equal(new[] { entryA.ItemId, entryB.ItemId }.Order(StringComparer.Ordinal), posted.PostedItemIds.Order(StringComparer.Ordinal));
        Assert.Equal(2m, invoice.Lines.Sum(line => line.Quantity));
        Assert.Equal(BillableReviewState.NonBillable, superseded.EffectiveReviewState);
        Assert.Contains(superseded.Adjustments, adjustment => adjustment.Action == BillableReviewActions.NonBillable && adjustment.UserId is null);
    }

    [Fact]
    public async Task Overage_TotalAlreadyPosted_LaterEntriesTakenOff()
    {
        // Arrange: the total was posted before time approval billed the entries.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var total = await AddItemAsync(harness, "Overage November", 1m, 150m, new DateOnly(2026, 11, 30), item =>
        {
            item.Kind = DocumentLineKind.Time;
            item.SourceType = "Agreement";
            item.AgreementId = "agr-1";
            item.PeriodStart = new DateOnly(2026, 11, 1);
            item.PeriodEnd = new DateOnly(2026, 11, 30);
        });
        await ReviewAsync(harness, review => review.ApproveAsync([total.ItemId], _reviewer, TestContext.Current.CancellationToken));
        var first = await PostAsync(harness, new DateOnly(2026, 12, 1));
        var entry = await AddItemAsync(harness, "60 min on Nov 10", 1m, 150m, new DateOnly(2026, 11, 10), item =>
        {
            item.Kind = DocumentLineKind.Time;
            item.SourceType = "TimeEntry";
            item.AgreementId = "agr-1";
        });
        await ReviewAsync(harness, review => review.ApproveAsync([entry.ItemId], _reviewer, TestContext.Current.CancellationToken));

        // Act
        var second = await PostAsync(harness, new DateOnly(2026, 12, 1));

        // Assert
        Assert.Equal([total.ItemId], first.PostedItemIds);
        Assert.Empty(second.PostedItemIds);
        Assert.Equal([entry.ItemId], second.SupersededItemIds);
    }

    private static Task<BillableItem> AddItemAsync(InvoicingTestHarness harness, string description, decimal quantity, decimal price, DateOnly? date = null, Action<BillableItem> configure = null)
        => harness.InScopeAsync(async services =>
        {
            var manager = services.GetRequiredService<IBillableItemManager>();
            var item = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            item.Party = _account;
            item.PartyName = "Fabrikam Ltd.";
            item.Kind = DocumentLineKind.Service;
            item.Date = date ?? new DateOnly(2026, 11, 10);
            item.Description = description;
            item.Quantity = quantity;
            item.UnitCost = price;
            item.Currency = "USD";
            configure?.Invoke(item);
            await manager.CreateAsync(item, TestContext.Current.CancellationToken);

            return item;
        });

    private static Task<BillableItem> FindAsync(InvoicingTestHarness harness, string id)
        => harness.InScopeAsync(services => services.GetRequiredService<IBillableItemManager>().FindByIdAsync(id, TestContext.Current.CancellationToken).AsTask());

    private static Task<T> ReviewAsync<T>(InvoicingTestHarness harness, Func<IBillingReviewService, Task<T>> action)
        => harness.InScopeAsync(services => action(services.GetRequiredService<IBillingReviewService>()));

    private static Task<BillingPostResult> PostAsync(InvoicingTestHarness harness, DateOnly cutOff)
        => ReviewAsync(harness, review => review.PostAsync(new BillingPostRequest { CutOffDate = cutOff, Reviewer = _reviewer }, TestContext.Current.CancellationToken));
}
