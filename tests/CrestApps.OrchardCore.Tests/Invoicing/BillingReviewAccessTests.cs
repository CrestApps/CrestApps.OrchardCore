using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Billing;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// Who may do what in billing review: someone who reviews the billing of the accounts they look after sees only those
/// accounts' items; only someone allowed to post billing saves a posting rule that posts, and the hourly rule posts only
/// while they still may; posting posts what its page showed; the posting rule editor names the sources the modules
/// registered.
/// </summary>
public sealed class BillingReviewAccessTests
{
    [Fact]
    public async Task ReviewScope_IsEveryCustomer_MyAccounts_OrNothing()
    {
        // Arrange
        await using var harness = await CalendarTestHarness.CreateAsync(configure: null, createSchema: null, indexProviders: [], collections: []);
        var service = new BillingReviewAccessService(harness.Services.GetRequiredService<IAuthorizationService>(), [Scopes()]);

        // Act
        var finance = await service.GetScopeAsync(CalendarTestHarness.User("u1", InvoicingPermissions.ReviewBilling.Name), TestContext.Current.CancellationToken);
        var poster = await service.GetScopeAsync(CalendarTestHarness.User("u1", InvoicingPermissions.PostBilling.Name), TestContext.Current.CancellationToken);
        var accountManager = await service.GetScopeAsync(CalendarTestHarness.User("u1", InvoicingPermissions.ReviewAccountBilling.Name), TestContext.Current.CancellationToken);
        var other = await service.GetScopeAsync(CalendarTestHarness.User("u1", InvoicingPermissions.ViewInvoices.Name), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(finance.All);
        Assert.True(poster.All);
        Assert.False(accountManager.All);
        Assert.True(accountManager.Includes(Item("account-a")));
        Assert.False(accountManager.Includes(Item("account-b")));
        Assert.Null(other);
    }

    [Fact]
    public async Task ReviewQueue_OfMyAccounts_ListsOnlyTheirItems()
    {
        // Arrange
        await using var harness = await InvoicingTestHarness.CreateAsync();
        await AddAsync(harness, Item("account-a"), Item("account-b"));

        // Act
        var mine = await harness.InScopeAsync(services => services.GetRequiredService<IBillingReviewService>().PageAsync(new BillingReviewQuery { AccountIds = ["account-a"] }, 1, 50, TestContext.Current.CancellationToken));
        var all = await harness.InScopeAsync(services => services.GetRequiredService<IBillingReviewService>().PageAsync(new BillingReviewQuery(), 1, 50, TestContext.Current.CancellationToken));
        var none = await harness.InScopeAsync(services => services.GetRequiredService<IBillingReviewService>().PageAsync(new BillingReviewQuery { AccountIds = [] }, 1, 50, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal("account-a", Assert.Single(mine.Items).Party.Id);
        Assert.Equal(2, all.Count);
        Assert.Empty(none.Items);
    }

    [Fact]
    public async Task PostingRule_PostsOnlyWithThePermissionOfWhoSavedIt()
    {
        // Arrange: a rule that posts at once, which nobody allowed to post billing saved.
        await using var harness = await InvoicingTestHarness.CreateAsync();
        var item = Item("account-a");
        item.ReviewState = BillableReviewState.Pending;
        item.SourceType = "Expense";
        await AddAsync(harness, item);
        await harness.InScopeAsync(async services =>
        {
            await services.GetRequiredService<ICatalogManager<BillingPostingRule>>().CreateAsync(new BillingPostingRule { ItemId = "rule-1", Name = "Expenses", SourceType = "Expense", PostImmediately = true, Enabled = true });

            return true;
        });

        // Act
        var approved = await harness.InScopeAsync(services => services.GetRequiredService<IBillingReviewService>().ApplyPostingRulesAsync(new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 31), TestContext.Current.CancellationToken));
        var stored = await harness.InScopeAsync(services => services.GetRequiredService<IBillableItemManager>().FindByIdAsync(item.ItemId, TestContext.Current.CancellationToken).AsTask());

        // Assert: approved by the rule, not posted.
        Assert.Equal(1, approved);
        Assert.Equal(BillableReviewState.Approved, stored.ReviewState);
        Assert.False(stored.IsBilled);
    }

    [Fact]
    public async Task PostingRuleEditor_OnlyAPosterSavesARuleThatPosts()
    {
        // Arrange
        var reviewer = CalendarTestHarness.User("rev", InvoicingPermissions.ReviewBilling.Name);
        var poster = CalendarTestHarness.User("fin", InvoicingPermissions.PostBilling.Name);
        var model = new BillingPostingRuleViewModel { Name = "Time", SourceType = "TimeEntry", PostImmediately = true, Enabled = true };

        // Act
        var (byReviewer, reviewerErrors) = await SaveAsync(reviewer, model);
        var (byPoster, posterErrors) = await SaveAsync(poster, model);

        // Assert
        Assert.Equal(1, reviewerErrors);
        Assert.False(byReviewer.PostImmediately);
        Assert.Null(byReviewer.PostingAuthorizedByUserId);
        Assert.Equal(0, posterErrors);
        Assert.True(byPoster.PostImmediately);
        Assert.Equal("fin", byPoster.PostingAuthorizedByUserId);
    }

    [Fact]
    public void PreviewToken_ChangesWithTheDayAndTheItems()
    {
        // Arrange
        var day = new DateOnly(2026, 12, 28);

        // Act
        var shown = BillingReviewController.PreviewTokenOf(day, ["b", "a"]);
        var sameInAnotherOrder = BillingReviewController.PreviewTokenOf(day, ["a", "b"]);
        var anotherDay = BillingReviewController.PreviewTokenOf(day.AddDays(1), ["a", "b"]);
        var oneMore = BillingReviewController.PreviewTokenOf(day, ["a", "b", "c"]);

        // Assert
        Assert.Equal(shown, sameInAnotherOrder);
        Assert.NotEqual(shown, anotherDay);
        Assert.NotEqual(shown, oneMore);
    }

    private static async Task<(BillingPostingRule Rule, int Errors)> SaveAsync(ClaimsPrincipal user, BillingPostingRuleViewModel model)
    {
        await using var harness = await CalendarTestHarness.CreateAsync(configure: null, createSchema: null, indexProviders: [], collections: []);
        var http = new Mock<IHttpContextAccessor>();
        http.SetupGet(accessor => accessor.HttpContext).Returns(new DefaultHttpContext { User = user });
        var options = new BillableItemSourceOptions();
        options.Sources["TimeEntry"] = new BillableItemSource(LocalizationSource.Create<BillingReviewAccessTests>("Time"));
        var localizer = new Mock<IStringLocalizer<BillingPostingRuleDisplayDriver>>();
        localizer.Setup(value => value[It.IsAny<string>()]).Returns((string name) => new LocalizedString(name, name));
        var driver = new BillingPostingRuleDisplayDriver(http.Object, harness.Services.GetRequiredService<IAuthorizationService>(), Options.Create(options), Mock.Of<IStringLocalizerFactory>(), localizer.Object);
        var rule = new BillingPostingRule();
        var updater = new FakeUpdateModel(model);

        await driver.UpdateAsync(rule, new UpdateEditorContext(null, string.Empty, false, string.Empty, null, null, updater));

        return (rule, updater.ModelState.ErrorCount);
    }

    private static async Task AddAsync(InvoicingTestHarness harness, params BillableItem[] items)
        => await harness.InScopeAsync(async services =>
        {
            foreach (var item in items)
            {
                await services.GetRequiredService<IBillableItemManager>().CreateAsync(item, TestContext.Current.CancellationToken);
            }

            return true;
        });

    private static BillableItem Item(string account)
        => new()
        {
            ItemId = Guid.NewGuid().ToString("n")[..26],
            Party = new PartyRef(PartyKinds.Account, account),
            PartyName = account,
            Date = new DateOnly(2026, 12, 1),
            Description = "Work for " + account,
            Quantity = 1m,
            UnitCost = 100m,
            Currency = "USD",
            ReviewState = BillableReviewState.Approved,
        };

    // u1 looks after account A.
    private static IAccountScopeService Scopes()
    {
        var scopes = new Mock<IAccountScopeService>();
        scopes.Setup(value => value.GetAccountIdsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => (IReadOnlyCollection<string>)(userId == "u1" ? ["account-a"] : Array.Empty<string>()));

        return scopes.Object;
    }
}
