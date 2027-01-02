using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// The client portal's sections in the browser: a portal administrator of an account finds My Invoices,
/// Agreements, Projects and Quotes on the portal page, reads the agreement's balance, approves a change order of the
/// project, and opens a quote on its signing page. No internal figure is on the pages.
/// </summary>
public sealed class PortalSectionsTests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public PortalSectionsTests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task Portal_ShowsTheV2Sections_AndApprovesAChangeOrder()
    {
        _site.SkipWhenUnavailable();

        if (_site.Host is null)
        {
            Assert.Skip("The portal's records are seeded through the hosted site; a running site named by PROFESSIONAL_SERVICES_SITE_URL can't be seeded.");
        }

        // Arrange: a portal administrator of an account with an agreement, a project with a change order, and a sent quote.
        var suffix = Guid.NewGuid().ToString("n")[..6];
        var userName = "portal-" + suffix;
        var seeded = await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var token = TestContext.Current.CancellationToken;
            var today = DateOnly.FromDateTime(services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow);
            var user = new User { UserName = userName, Email = userName + "@example.com", EmailConfirmed = true, IsEnabled = true };
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(user, TestSiteLogin.Password);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(error => error.Description)));

            // The Professional Services recipe requires a second factor of some roles: the user has one, and signs in below with a cookie.
            await users.SetTwoFactorEnabledAsync(user, true);

            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);
            account.DisplayText = "Northwind " + suffix;
            account.Alter<AccountMembersPart>(part => part.Members = [new AccountMember { UserId = user.UserId, UserName = user.UserName, Email = user.Email, Role = AccountMemberRole.Admin }]);
            await contentManager.CreateAsync(account, VersionOptions.Published);

            var agreements = services.GetRequiredService<IAgreementManager>();
            var agreement = await agreements.NewAsync(cancellationToken: token);
            agreement.Name = "Northwind support block";
            agreement.AccountId = account.ContentItemId;
            agreement.Kind = AgreementKinds.BlockHours;
            agreement.Currency = "USD";
            agreement.Status = AgreementStatus.Active;
            agreement.TimeZoneId = "UTC";
            agreement.StartDate = today.AddMonths(-1);
            agreement.Entitlements = [new AgreementEntitlement { Id = "hours", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month }];
            agreement.Additions = [new AgreementAddition { Id = "fee", Description = "Support block", Quantity = 1m, UnitPrice = 4321.09m }];
            agreement.CoverageRules = [new CoverageRule { Include = true }];
            await agreements.CreateAsync(agreement, token);

            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: token);
            project.Name = "Northwind rollout";
            project.AccountId = account.ContentItemId;
            project.Currency = "USD";
            project.StartDate = today;
            var projectResult = await services.GetRequiredService<IProjectService>().CreateAsync(project, token);
            Assert.True(projectResult.Succeeded, string.Join(" ", projectResult.Errors));

            var milestone = await services.GetRequiredService<ICatalogManager<ProjectTask>>().NewAsync(cancellationToken: token);
            milestone.ProjectId = projectResult.Value.ItemId;
            milestone.Title = "Go-live";
            milestone.DurationMinutes = 0;
            await services.GetRequiredService<IProjectTaskService>().CreateAsync(milestone, token);

            var changeOrders = services.GetRequiredService<IChangeOrderService>();
            var changeOrder = await changeOrders.CreateAsync(new ChangeOrder { ProjectId = projectResult.Value.ItemId, Title = "More mailboxes", EffortDeltaMinutes = 600, AmountDelta = 1234.56m }, token);
            Assert.True(changeOrder.Succeeded, string.Join(" ", changeOrder.Errors));
            await changeOrders.SubmitAsync(changeOrder.Value.ItemId, new ClaimsPrincipal(), token);

            var estimates = services.GetRequiredService<IEstimateManager>();
            var estimate = await estimates.NewAsync(cancellationToken: token);
            estimate.Currency = "USD";
            estimate.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, account.ContentItemId), Contact = new() { Name = "Northwind" } };
            estimate.Lines = [new DocumentLine { Id = "fw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 1m, UnitPrice = 900m }];
            await estimates.CreateAsync(estimate, token);

            return (AgreementNumber: agreement.Number, ProjectId: projectResult.Value.ItemId, EstimateId: estimate.ItemId);
        });

        var sent = await _site.Host.InTenantAsync(_site.Tenant, services => services.GetRequiredService<IEstimateCommandService>().SendAsync(seeded.EstimateId, TestContext.Current.CancellationToken));
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        // Signed in with the cookie the site issues after both factors.
        var cookies = await _site.Host.InTenantAsync(_site.Tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var options = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
            var now = DateTimeOffset.UtcNow;
            var value = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = now.AddHours(1) }, IdentityConstants.ApplicationScheme));
            var http = new DefaultHttpContext();
            options.CookieManager.AppendResponseCookie(http, options.Cookie.Name, value, new CookieOptions());

            return http.Response.Headers.SetCookie
                .Select(header => header.Split(';', 2)[0].Split('=', 2))
                .Select(pair => new Cookie { Name = pair[0], Value = pair[1], Url = _site.SiteUrl.ToString() })
                .ToList();
        });

        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        await context.AddCookiesAsync(cookies);
        var page = await context.NewPageAsync();

        // Act: the portal page, then each section.
        await page.GotoAsync("portal");
        var sections = await page.Locator("[data-section]").EvaluateAllAsync<string[]>("cards => cards.map(card => card.dataset.section)");

        await page.Locator("[data-section='Agreements']").ClickAsync();
        await page.Locator(".portal-agreements a").First.ClickAsync();
        var agreementText = await page.Locator("body").InnerTextAsync();

        await page.GotoAsync("portal");
        await page.Locator("[data-section='Projects']").ClickAsync();
        await page.Locator(".portal-projects a").First.ClickAsync();
        await page.Locator(".portal-change-orders button[name='approve'][value='true']").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var projectText = await page.Locator("body").InnerTextAsync();
        var approveButtonsLeft = await page.Locator(".portal-change-orders button[name='approve']").CountAsync();

        await page.GotoAsync("portal");
        await page.Locator("[data-section='Quotes']").ClickAsync();
        await page.Locator(".portal-estimates a").First.ClickAsync();
        await page.WaitForURLAsync(url => url.Contains("/estimates/view/", StringComparison.OrdinalIgnoreCase));
        var quoteText = await page.Locator("body").InnerTextAsync();

        // Assert
        Assert.Contains("MyInvoices", sections);
        Assert.Contains("Agreements", sections);
        Assert.Contains("Projects", sections);
        Assert.Contains("Quotes", sections);
        Assert.Contains(seeded.AgreementNumber, agreementText, StringComparison.Ordinal);
        Assert.Contains("10 hours left", agreementText, StringComparison.Ordinal);
        Assert.DoesNotContain("4,321.09", agreementText, StringComparison.Ordinal);
        Assert.Contains("Applied", projectText, StringComparison.Ordinal);
        Assert.Equal(0, approveButtonsLeft);
        Assert.DoesNotContain("1,234.56", projectText, StringComparison.Ordinal);
        Assert.Contains("Firewall", quoteText, StringComparison.Ordinal);
    }
}
