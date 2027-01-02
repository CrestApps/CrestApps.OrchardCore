using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Expenses;

/// <summary>
/// The page of an expense report, for the person who writes it: an expense charged to something that is no customer is
/// refused beside its field, the page says where a submitted report is decided, and withdrawing the approval request
/// gives the report back to change and submit again.
/// </summary>
public sealed class ExpenseReportJourneyTests
{
    private const string PolicyName = "JourneyExpenseReports";
    private const string NoteType = "JourneyInternalNote";
    private const string NoteTitle = "Journey internal note about a merger";

    private readonly SiteFixture _site;

    public ExpenseReportJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AWithdrawnRequest_GivesTheReportBack_ToChangeAndSubmitAgain(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var (accountId, accountName, noteId) = await ArrangeAsync(decidedInApprovals: true);
        var waiting = page.Page.Locator("[data-expense-decided-in='approvals']");

        // Act 1: a new report, with an expense charged to a content item that is no customer.
        await CreateReportAsync(page);
        var reportPath = new Uri(page.Page.Url).PathAndQuery.TrimStart('/');
        await FillExpenseAsync(page, noteId);
        await SaveExpenseAsync(page);

        // Assert: refused beside the field, and the record isn't named.
        await Assertions.Expect(page.Page.Locator("[data-valmsg-for='NewItem.AccountId']")).ToHaveTextAsync("Choose a customer you can view.");
        Assert.DoesNotContain(NoteTitle, await page.Page.ContentAsync(), StringComparison.Ordinal);
        Assert.Equal("Taxi to the customer", await page.Page.Locator("#NewItem_Description").InputValueAsync());
        await CheckAsync(page, "Expense-report-customer-refused");

        // Act 2: charged to a customer, then submitted.
        await FillExpenseAsync(page, accountId);
        await SaveExpenseAsync(page);
        await Assertions.Expect(page.Page.Locator("[data-expense-id]")).ToContainTextAsync(accountName);
        await CheckAsync(page, "Expense-report-draft");
        await SubmitAsync(page);

        // Assert: the page says where the decision is made, and how to take the report back.
        await Assertions.Expect(waiting).ToContainTextAsync("waits in Approvals");
        await Assertions.Expect(waiting).ToContainTextAsync("withdraw the request");
        await CheckAsync(page, "Expense-report-waiting");
        // The colors change with a transition, so the contrast is measured once it has ended.
        await page.Page.EvaluateAsync("() => { document.documentElement.setAttribute('data-bs-theme', 'dark'); return Promise.allSettled(document.getAnimations().filter(animation => animation instanceof CSSTransition).map(animation => animation.finished)).then(() => true); }");
        await CheckAsync(page, "Expense-report-waiting-dark");

        // Act 3: the request is opened with the keyboard and withdrawn. On a phone the action bar keeps its less used
        // actions in a menu.
        await OpenApprovalWithTheKeyboardAsync(page, waiting.GetByRole(AriaRole.Link));
        await page.Page.WaitForURLAsync("**/approvals/decide/*");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var withdraw = page.Page.Locator(".action-bar-bottom a[data-title='Withdraw']");

        if (!await withdraw.IsVisibleAsync())
        {
            await page.Page.Locator(".action-bar-bottom [data-bs-toggle='dropdown']").First.ClickAsync();
        }

        await withdraw.ClickAsync();
        await page.Page.Locator(".modal.show #modalOkButton").ClickAsync();
        await page.Page.GetByText("The request was withdrawn.").WaitForAsync();
        await OpenAsync(page, reportPath);

        // Assert: a draft again, with nothing to decide.
        await Assertions.Expect(waiting).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.Locator("#decision-form")).ToHaveCountAsync(0);
        await Assertions.Expect(page.Page.Locator("#expense-item-form")).ToBeVisibleAsync();
        await CheckAsync(page, "Expense-report-withdrawn");

        // Act 4: submitted again, it waits again.
        await SubmitAsync(page);
        await Assertions.Expect(waiting).ToContainTextAsync("waits in Approvals");
        await CheckAsync(page, "Expense-report-submitted-again");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task WithoutAnApprovalPolicy_ThePageSaysItIsDecidedHere(string viewportName)
    {
        // Arrange
        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        var (accountId, _, _) = await ArrangeAsync(decidedInApprovals: false);

        // Act
        await CreateReportAsync(page);
        await FillExpenseAsync(page, accountId);
        await SaveExpenseAsync(page);
        await Assertions.Expect(page.Page.Locator("[data-expense-id]")).ToHaveCountAsync(1);
        await SubmitAsync(page);

        // Assert
        await Assertions.Expect(page.Page.Locator("[data-expense-decided-in='page']")).ToContainTextAsync("decides this report on this page");
        await Assertions.Expect(page.Page.Locator("[data-expense-decided-in='approvals']")).ToHaveCountAsync(0);
        await CheckAsync(page, "Expense-report-decided-on-page");
    }

    private static async Task CreateReportAsync(SitePage page)
    {
        await OpenAsync(page, "Admin/my-work/expenses/create");
        await page.Page.Locator("#Title").FillAsync("Customer visit");
        await page.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await page.Page.WaitForURLAsync("**/expenses/report/*");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task FillExpenseAsync(SitePage page, string customerId)
    {
        await page.Page.Locator("#NewItem_CategoryId").SelectOptionAsync(new SelectOptionValue { Label = "Journey travel" });
        await page.Page.Locator("#NewItem_Description").FillAsync("Taxi to the customer");
        await page.Page.Locator("#NewItem_Merchant").FillAsync("City Cabs");
        await page.Page.Locator("#NewItem_Amount").FillAsync("18.50");
        await page.Page.Locator("#NewItem_Currency").FillAsync("USD");
        await page.Page.Locator("#NewItem_Billable").CheckAsync();

        // The picker adds what its search found as an option and selects it.
        await page.Page.EvaluateAsync("value => document.querySelector(\"select[name='NewItem.AccountId']\").add(new Option('Chosen', value, true, true))", customerId);
    }

    // What the caller expects next waits for the page the post answers with.
    private static Task SaveExpenseAsync(SitePage page)
        => page.Page.Locator("#expense-item-form button[type='submit']").ClickAsync();

    private static Task SubmitAsync(SitePage page)
        => page.Page.GetByRole(AriaRole.Button, new() { Name = "Submit for approval" }).ClickAsync();

    // Tabs from the breadcrumb to the link in the notice, as someone without a mouse does.
    private static async Task OpenApprovalWithTheKeyboardAsync(SitePage page, ILocator link)
    {
        await page.Page.GetByRole(AriaRole.Navigation, new() { Name = "Breadcrumb" }).GetByRole(AriaRole.Link).FocusAsync();

        for (var presses = 0; presses < 5 && !await link.EvaluateAsync<bool>("element => element === document.activeElement"); presses++)
        {
            await page.Page.Keyboard.PressAsync("Tab");
        }

        await Assertions.Expect(link).ToBeFocusedAsync();
        Assert.True(await link.EvaluateAsync<bool>("element => element.matches(':focus-visible') && (getComputedStyle(element).outlineStyle !== 'none' || getComputedStyle(element).boxShadow !== 'none')"), "The focused link shows no focus ring.");
        await page.ScreenshotAsync("Expense-report-waiting-keyboard");
        await page.Page.Keyboard.PressAsync("Enter");
    }

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    // The features, a category, an approval policy that is on or off, a customer and a content item that is no customer.
    private async Task<(string AccountId, string AccountName, string NoteId)> ArrangeAsync(bool decidedInApprovals)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey makes its records on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, AccountsConstants.Feature, ApprovalsConstants.Features.Approvals, ExpensesConstants.Features.Expenses);

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var categories = services.GetRequiredService<ICatalogManager<ExpenseCategory>>();

            if ((await categories.GetAllAsync(cancellationToken)).All(category => category.Name != "Journey travel"))
            {
                var category = await categories.NewAsync(cancellationToken: cancellationToken);

                category.Name = "Journey travel";
                category.Enabled = true;
                await categories.CreateAsync(category, cancellationToken);
            }

            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var policy = await policies.FindByNameAsync(PolicyName, cancellationToken);
            var isNew = policy is null;

            policy ??= await policies.NewAsync(cancellationToken: cancellationToken);
            policy.Name = PolicyName;
            policy.Title = "Expense reports";
            policy.Type = ExpensesConstants.ApprovalTypes.ExpenseReport;
            policy.Enabled = decidedInApprovals;
            policy.Stages = [new ApprovalStage { Title = "Finance", RequiredApprovals = 1, Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = ExpensesPermissions.ApproveExpenses.Name }] }];

            if (isNew)
            {
                await policies.CreateAsync(policy, cancellationToken);
            }
            else
            {
                await policies.UpdateAsync(policy, cancellationToken: cancellationToken);
            }

            await services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(NoteType, type => type.WithDisplayName("Internal note"));

            var accountName = "Contoso Harbor " + Guid.NewGuid().ToString("N")[..6];

            return (await ContentAsync(services, AccountsConstants.ContentTypes.Account, accountName), accountName, await ContentAsync(services, NoteType, NoteTitle));
        });
    }

    private static async Task<string> ContentAsync(IServiceProvider services, string type, string title)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var item = await contentManager.NewAsync(type);

        item.DisplayText = title;
        await contentManager.CreateAsync(item, VersionOptions.Published);

        return item.ContentItemId;
    }
}
