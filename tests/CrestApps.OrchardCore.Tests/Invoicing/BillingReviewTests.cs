using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// Billing review: reviewers approve, adjust with a reason (before and after kept), mark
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
    public async Task ARuleThatPostsAtOnce_PostsAnItemOnceItsCutOffDayComes()
    {
        // Arrange: posting stops five days before today; time was recorded on December 28.
        await using var harness = await RuleHarnessAsync();
        var item = await AddItemAsync(harness, "Remote support", 1m, 100m, new DateOnly(2026, 12, 28), entry => entry.SourceType = "TimeEntry");

        // Act: the hourly task on the day itself, the day before the cut-off reaches it, and the day it does.
        foreach (var today in new[] { new DateOnly(2026, 12, 28), new DateOnly(2027, 1, 1) })
        {
            var cutOff = today.AddDays(-5);
            await ReviewAsync(harness, review => review.ApplyPostingRulesAsync(today, cutOff, TestContext.Current.CancellationToken));
        }

        var waiting = await FindAsync(harness, item.ItemId);

        for (var run = 0; run < 2; run++)
        {
            var today = new DateOnly(2027, 1, 2);
            var cutOff = today.AddDays(-5);
            await ReviewAsync(harness, review => review.ApplyPostingRulesAsync(today, cutOff, TestContext.Current.CancellationToken));
        }

        var posted = await FindAsync(harness, item.ItemId);

        // Assert: it waits in the queue, where it can still be reviewed, and is then on an invoice.
        Assert.False(waiting.IsBilled);
        Assert.True(posted.IsBilled);
        Assert.Equal(BillableReviewState.Pending, waiting.EffectiveReviewState);
    }

    [Fact]
    public async Task ADeferredItem_ComesBackOnItsDay_WhateverTheCutOff()
    {
        // Arrange: deferred until December 10, with posting that stops five days before today.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var item = await AddItemAsync(harness, "Next week's work", 1m, 100m, new DateOnly(2026, 12, 1));
        await ReviewAsync(harness, review => review.DeferAsync([item.ItemId], new DateOnly(2026, 12, 10), "Bill it with the rest", _reviewer, TestContext.Current.CancellationToken));

        // Act
        var states = new List<BillableReviewState>();

        foreach (var today in new[] { new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 10) })
        {
            var cutOff = today.AddDays(-5);
            await ReviewAsync(harness, review => review.ApplyPostingRulesAsync(today, cutOff, TestContext.Current.CancellationToken));
            states.Add((await FindAsync(harness, item.ItemId)).EffectiveReviewState);
        }

        // Assert
        Assert.Equal([BillableReviewState.Deferred, BillableReviewState.Pending], states);
    }

    [Fact]
    public async Task ARulesApproval_ThatCouldNotBePosted_IsPostedByALaterRun_ButNotWhatAReviewerApprovedOrTookOff()
    {
        // Arrange: a rule allowed to post only from its second run on, an item a reviewer approved, and one whose posting is
        // reversed later.
        var mayPost = false;
        await using var harness = await RuleHarnessAsync(() => mayPost);
        var byRule = await AddItemAsync(harness, "By the rule", 1m, 100m, configure: entry => entry.SourceType = "TimeEntry");
        var byReviewer = await AddItemAsync(harness, "By a reviewer", 1m, 100m, configure: entry => entry.SourceType = "TimeEntry");
        await ReviewAsync(harness, review => review.ApproveAsync([byReviewer.ItemId], _reviewer, TestContext.Current.CancellationToken));
        var day = new DateOnly(2026, 11, 30);
        Task RunAsync() => ReviewAsync(harness, review => review.ApplyPostingRulesAsync(day, day, TestContext.Current.CancellationToken));

        // Act
        await RunAsync();
        var first = await FindAsync(harness, byRule.ItemId);
        mayPost = true;
        await RunAsync();
        var second = await FindAsync(harness, byRule.ItemId);
        await ReviewAsync(harness, review => review.ReverseAsync([byRule.ItemId], "Not this month", _reviewer, TestContext.Current.CancellationToken));
        await RunAsync();
        var reversed = await FindAsync(harness, byRule.ItemId);

        // Assert
        Assert.Equal((BillableReviewState.Approved, false), (first.ReviewState, first.IsBilled));
        Assert.True(second.IsBilled);
        Assert.False(reversed.IsBilled);
        Assert.False((await FindAsync(harness, byReviewer.ItemId)).IsBilled);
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

    // Billing with an enabled rule that approves time and posts it at once.
    private static async Task<InvoicingTestHarness> RuleHarnessAsync(Func<bool> mayPost = null)
    {
        var authorizer = new Mock<IBillingPostingRuleAuthorizer>();
        authorizer.Setup(service => service.CanPostAsync(It.IsAny<BillingPostingRule>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => mayPost?.Invoke() ?? true);

        var harness = await InvoicingTestHarness.CreateAsync(configureServices: services => services.AddSingleton(authorizer.Object));

        await harness.InScopeAsync(async services =>
        {
            await services.GetRequiredService<ICatalogManager<BillingPostingRule>>().CreateAsync(new BillingPostingRule { ItemId = "rule-1", Name = "Time", SourceType = "TimeEntry", PostImmediately = true, Enabled = true });

            return true;
        });

        return harness;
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
