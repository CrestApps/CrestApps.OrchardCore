using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// Expenses in the browser: the administrator starts an expense report from My Work &gt; Expenses, adds an
/// expense with its receipt and submits it; the report waits in Approvals (the Professional Services recipe's Expense reports policy);
/// withdrawing the request there gives the report back, and once it is submitted again another administrator approves
/// it; the report shows as approved, is listed under Content &gt; Expenses and is
/// in the reimbursement export; the Billing Review page opens.
/// </summary>
public sealed class ExpensesW9Tests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public ExpensesW9Tests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task SubmitFromMyExpenses_ApproveInApprovals_ReadyToReimburse()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("This test makes the second administrator through the hosted site.");
        }

        // Arrange: a second administrator to approve, since no one approves their own report.
        var leadName = "approver" + Guid.NewGuid().ToString("n")[..6];
        await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var created = await services.GetRequiredService<UserManager<IUser>>().CreateAsync(new User { UserName = leadName, Email = leadName + "@example.com", EmailConfirmed = true, RoleNames = ["Administrator"] }, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));
        });

        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();
        await SignInAsync(page, _site.UserName, _site.Password);

        // Act: My Expenses, a new report, one expense with a receipt, submitted.
        var mine = await page.GotoAsync("Admin/my-work/expenses");
        Assert.True(mine?.Ok, $"My Expenses answered {mine?.Status}: {await page.Locator("body").InnerTextAsync()}");
        var empty = await page.Locator("body").InnerTextAsync();

        await page.Locator("a:has-text('New expense report')").ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("/expenses/create", StringComparison.OrdinalIgnoreCase));
        await page.Locator("#Title").FillAsync("Customer visit");
        await page.Locator(".action-bar-bottom button:has-text('Create')").ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("/expenses/report/", StringComparison.OrdinalIgnoreCase));
        var reportUrl = page.Url;

        await page.Locator("#NewItem_Date").FillAsync("2026-11-16");
        await page.Locator("#NewItem_CategoryId").SelectOptionAsync(new SelectOptionValue { Label = "Travel" });
        await page.Locator("#NewItem_Description").FillAsync("Taxi to the customer");
        await page.Locator("#NewItem_Merchant").FillAsync("City Cabs");
        await page.Locator("#NewItem_Amount").FillAsync("18.50");
        // The currency is a list of the managed currencies when Products manages some, else a box for the code.
        var currency = page.Locator("#NewItem_Currency");
        if (await currency.EvaluateAsync<string>("field => field.tagName") == "SELECT")
        {
            await currency.SelectOptionAsync("USD");
        }
        else
        {
            await currency.FillAsync("USD");
        }

        await page.Locator("#NewItem_Receipt").SetInputFilesAsync(new FilePayload { Name = "receipt.pdf", MimeType = "application/pdf", Buffer = MinimalPdf() });
        await page.Locator("#expense-item-form button[type='submit']").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var withExpense = await page.Locator("body").InnerTextAsync();

        await page.Locator(".action-bar-bottom button:has-text('Submit for approval')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var submitted = await page.Locator("body").InnerTextAsync();

        // Withdrawing the request gives the report back as a draft, which is submitted again.
        await page.Locator("[data-expense-decided-in='approvals'] a").ClickAsync();
        await page.Locator(".action-bar-bottom a[data-title='Withdraw']").ClickAsync();
        await page.Locator(".modal.show #modalOkButton").ClickAsync();
        await page.GetByText("The request was withdrawn.").WaitForAsync();
        await page.GotoAsync(reportUrl);
        var withdrawn = await page.Locator("body").InnerTextAsync();
        await page.Locator(".action-bar-bottom button:has-text('Submit for approval')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var resubmitted = await page.Locator("body").InnerTextAsync();
        var reportId = reportUrl.TrimEnd('/').Split('/')[^1].Split('?')[0];

        // The other administrator approves it in Approvals.
        var decided = await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var request = await services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(ExpensesConstants.ApprovalTypes.ExpenseReport, reportId, cancellationToken: TestContext.Current.CancellationToken);

            Assert.NotNull(request);

            var users = services.GetRequiredService<UserManager<IUser>>();
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await users.FindByNameAsync(leadName));

            return await services.GetRequiredService<IApprovalService>().DecideAsync(request, principal, ApprovalDecisionKind.Approve, "Fine.", TestContext.Current.CancellationToken);
        });

        await page.GotoAsync(reportUrl);
        var approved = await page.Locator("body").InnerTextAsync();
        var receipt = await page.Locator("a[href*='/attachments/']").First.GetAttributeAsync("href");
        var receiptResponse = await page.APIRequest.GetAsync(receipt);

        await page.GotoAsync("Admin/expenses/reports");
        var list = await page.Locator("body").InnerTextAsync();
        var export = await page.APIRequest.GetAsync("Admin/expenses/reports/reimbursements.csv");
        var csv = await export.TextAsync();

        var categories = await page.GotoAsync("Admin/expenses/categories");
        var categoryList = await page.Locator("body").InnerTextAsync();
        var review = await page.GotoAsync("Admin/commerce/billing-review");

        // Assert
        Assert.Contains("My expenses", empty, StringComparison.Ordinal);
        Assert.Contains("Taxi to the customer", withExpense, StringComparison.Ordinal);
        Assert.Contains("receipt.pdf", withExpense, StringComparison.Ordinal);
        Assert.Contains("submitted for approval", submitted, StringComparison.Ordinal);
        Assert.Contains("waits in Approvals", submitted, StringComparison.Ordinal);
        Assert.Contains("Draft", withdrawn, StringComparison.Ordinal);
        Assert.DoesNotContain("waits in Approvals", withdrawn, StringComparison.Ordinal);
        Assert.Contains("waits in Approvals", resubmitted, StringComparison.Ordinal);
        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
        Assert.Contains("Approved", approved, StringComparison.Ordinal);
        Assert.True(receiptResponse.Ok, $"The receipt answered {receiptResponse.Status}.");
        Assert.Contains("EXP-", list, StringComparison.Ordinal);
        Assert.True(export.Ok, $"The export answered {export.Status}.");
        Assert.Contains("18.50", csv, StringComparison.Ordinal);
        Assert.True(categories?.Ok, $"Categories answered {categories?.Status}.");
        Assert.Contains("Mileage", categoryList, StringComparison.Ordinal);
        Assert.True(review?.Ok, $"Billing Review answered {review?.Status}.");
    }

    // The smallest PDF the attachment format check accepts: a header, one empty page and a trailer.
    private static byte[] MinimalPdf()
        => System.Text.Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<</Type/Catalog/Pages 2 0 R>>endobj\n2 0 obj<</Type/Pages/Kids[3 0 R]/Count 1>>endobj\n3 0 obj<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n");

    private static async Task SignInAsync(IPage page, string userName, string password)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(userName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}
