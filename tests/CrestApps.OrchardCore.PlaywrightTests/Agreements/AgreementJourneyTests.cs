using System.Security.Claims;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.WorkOrders;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.PlaywrightTests.Agreements;

/// <summary>
/// The agreement contract model end to end: an administrator writes an agreement with an hours entitlement and a recurring
/// line for an account, activates it from the Lifecycle card and changes its allowance, and a member of the account sees it, with its balance, on
/// the customer portal's <c>account/agreements</c> pages.
/// </summary>
public sealed class AgreementJourneyTests
{
    private const string FrontTheme = "TheTheme";

    private readonly SiteFixture _site;

    public AgreementJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var viewport in Viewport.All)
            {
                data.Add(viewport.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Agreement_IsWrittenActivatedAndShownToTheAccountsMembers(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);
        await using var admin = await _site.OpenAsync(viewport);

        if (_site.Host is null)
        {
            Assert.Skip("The journey makes its account and member on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, AgreementsConstants.Features.Agreements, AccountsConstants.MembersFeature, FrontTheme);

        // The portal pages are reviewed in Orchard Core's own front theme.
        await using var theme = await _site.UseThemeAsync(FrontTheme);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var memberName = "member" + suffix;
        var agreementName = "Managed services " + suffix;
        var accountId = await CreateAccountWithMemberAsync(suffix, memberName);

        // Act: write the agreement.
        var createPath = $"Admin/agreements/create?accountId={accountId}";
        var created = await admin.GotoAsync(createPath);
        Assert.True(created?.Ok, $"{createPath} answered {created?.Status}.");

        await admin.Page.Locator("input[name='Agreement.Name']").FillAsync(agreementName);
        await admin.Page.Locator("input[name='Agreement.StartDate']").FillAsync(DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

        // Its recurring line is money, so the agreement says in which currency.
        await admin.Page.Locator("input[name='Agreement.Currency']").FillAsync("USD");

        var entitlements = Repeater(admin, "Add entitlement");
        await AddRowAsync(admin, entitlements, "Add entitlement");
        var entitlement = entitlements.Locator("[data-repeater-rows] > *").Last;
        await entitlement.Locator("select[name$='.Kind']").SelectOptionAsync(nameof(EntitlementKind.Hours));
        await entitlement.Locator("input[name$='.Name']").FillAsync("Support hours");
        await entitlement.Locator("input[name$='.Amount']").FillAsync("10");
        await entitlement.Locator("select[name$='.Period']").SelectOptionAsync(nameof(EntitlementPeriod.Month));

        var additions = Repeater(admin, "Add recurring line");
        await AddRowAsync(admin, additions, "Add recurring line");
        var addition = additions.Locator("[data-repeater-rows] > *").Last;
        await addition.Locator("input[name$='.Description']").FillAsync("Managed devices");
        await addition.Locator("input[name$='.Quantity']").FillAsync("5");
        await addition.Locator("input[name$='.UnitPrice']").FillAsync("25");
        await addition.Locator("select[name$='.ProRata']").SelectOptionAsync(nameof(AdditionProRata.Daily));

        await CheckAsync(admin, "Admin/agreements/create", "agreement-create");

        await admin.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var agreement = await FindAgreementAsync(accountId);
        Assert.NotNull(agreement);
        Assert.Equal(AgreementStatus.Draft, agreement.Status);

        // Act: activate it from the Lifecycle card.
        var editPath = $"Admin/agreements/edit/{agreement.ItemId}";
        var edited = await admin.GotoAsync(editPath);
        Assert.True(edited?.Ok, $"{editPath} answered {edited?.Status}.");

        await admin.Page.GetByRole(AriaRole.Button, new() { Name = "Activate", Exact = true }).ClickAsync();
        await admin.Page.Locator(".modal.show").GetByRole(AriaRole.Button, new() { Name = "Yes", Exact = true }).ClickAsync();
        await admin.Page.WaitForURLAsync(url => url.Contains("/agreements/edit/", StringComparison.OrdinalIgnoreCase) || url.Contains("/agreements", StringComparison.OrdinalIgnoreCase));
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        agreement = await FindAgreementAsync(accountId);
        Assert.Equal(AgreementStatus.Active, agreement.Status);
        Assert.Single(agreement.Entitlements);
        Assert.Equal(EntitlementKind.Hours, agreement.Entitlements[0].Kind);
        Assert.Equal(10m * 60, agreement.Entitlements[0].Amount);
        var line = Assert.Single(agreement.Additions);
        Assert.Equal(("Managed devices", 5m, 25m, AdditionProRata.Daily), (line.Description, line.Quantity, line.UnitPrice, line.ProRata));

        await admin.GotoAsync(editPath);
        await CheckAsync(admin, "Admin/agreements/edit", "agreement-edit-active");

        // Act: change what the agreement in force gives; the save leaves an amendment that says so.
        var saved = Repeater(admin, "Add entitlement").Locator("[data-repeater-rows] > *").First;
        await saved.GetByRole(AriaRole.Button, new() { Name = "Edit", Exact = true }).ClickAsync();
        await saved.Locator("input[name$='.Amount']").FillAsync("20");
        await admin.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await admin.GotoAsync(editPath);
        await Assertions.Expect(admin.Page.GetByText("Entitlements: Support hours: Amount: 10 hours → 20 hours")).ToBeVisibleAsync();
        await CheckAsync(admin, "Admin/agreements/edit", "agreement-edit-amended");

        // Act: the account's member opens the portal.
        await using var member = await _site.OpenAsync(viewport, signedIn: false);
        await member.SignInAsync(memberName, TestSiteLogin.Password);

        var list = await member.GotoAsync("account/agreements");
        Assert.True(list?.Ok, $"account/agreements answered {list?.Status}.");
        var row = member.Page.Locator($".portal-agreements a[data-number='{agreement.Number}']");
        await Assertions.Expect(row).ToBeVisibleAsync();
        await CheckAsync(member, "account/agreements", "agreement-portal-list");

        await row.ClickAsync();
        await member.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert
        await Assertions.Expect(member.Page.Locator("h1")).ToContainTextAsync(agreement.Number);
        await Assertions.Expect(member.Page.Locator(".portal-agreement-balances")).ToContainTextAsync("Support hours");
        Assert.DoesNotContain("Managed devices", await member.Page.Locator("body").InnerTextAsync(), StringComparison.Ordinal);
        await CheckAsync(member, "account/agreements/{id}", "agreement-portal-show");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Agreement_KeepsItsPricesAndButtons_FromThoseWhoMayNotUseThem(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);
        await using var admin = await _site.OpenAsync(viewport);

        if (_site.Host is null)
        {
            Assert.Skip("The journey makes its agreement and people on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, AgreementsConstants.Features.Agreements, WorkOrdersConstants.Features.Agreements);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var managerName = "manager" + suffix;
        var viewerName = "viewer" + suffix;
        await CreateUserWithPermissionsAsync(managerName, AgreementsPermissions.ManageAgreements.Name, AgreementsPermissions.ViewAgreements.Name);
        await CreateUserWithPermissionsAsync(viewerName, AgreementsPermissions.ViewAgreements.Name);
        var agreementId = await CreatePricedAgreementAsync("Furnace care " + suffix);
        var editPath = $"Admin/agreements/edit/{agreementId}";
        var visitsPath = $"Admin/work-orders/agreements/view/{agreementId}";

        // Act: a manager who can't see prices changes the kind of an entitlement with an overage rate.
        await using var manager = await _site.OpenAsync(viewport, signedIn: false);
        await manager.SignInAsync(managerName, TestSiteLogin.Password);

        var edited = await manager.GotoAsync(editPath);
        Assert.True(edited?.Ok, $"{editPath} answered {edited?.Status}.");

        var row = Repeater(manager, "Add entitlement").Locator("[data-repeater-rows] > *").First;
        await row.GetByRole(AriaRole.Button, new() { Name = "Edit", Exact = true }).ClickAsync();
        await row.Locator("select[name$='.Kind']").SelectOptionAsync(nameof(EntitlementKind.Incidents));
        await manager.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await manager.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert: the change is refused, and the price is kept.
        await Assertions.Expect(manager.Page.GetByText("You can't see prices, so you can't remove an entitlement that has one", new() { Exact = false }).First).ToBeVisibleAsync();
        await CheckAsync(manager, "Admin/agreements/edit", "agreement-edit-price-kept");

        var kept = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services =>
            services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken).AsTask());
        Assert.Equal((EntitlementKind.Hours, 150m), (kept.Entitlements[0].Kind, kept.Entitlements[0].OverageRate));

        // The visits page offers changes to the administrator, and none to someone who may only view.
        var managed = await admin.GotoAsync(visitsPath);
        Assert.True(managed?.Ok, $"{visitsPath} answered {managed?.Status}.");
        await Assertions.Expect(admin.Page.GetByRole(AriaRole.Button, new() { Name = "Make due work orders now" })).ToHaveCountAsync(1);
        await CheckAsync(admin, "Admin/work-orders/agreements/view", "agreement-visits-manager");

        await using var viewer = await _site.OpenAsync(viewport, signedIn: false);
        await viewer.SignInAsync(viewerName, TestSiteLogin.Password);

        var viewed = await viewer.GotoAsync(visitsPath);
        Assert.True(viewed?.Ok, $"{visitsPath} answered {viewed?.Status}.");
        await Assertions.Expect(viewer.Page.GetByRole(AriaRole.Button, new() { Name = "Make due work orders now" })).ToHaveCountAsync(0);
        await Assertions.Expect(viewer.Page.GetByRole(AriaRole.Link, new() { Name = "Edit", Exact = true })).ToHaveCountAsync(0);
        await CheckAsync(viewer, "Admin/work-orders/agreements/view", "agreement-visits-viewer");
    }

    private Task CreateUserWithPermissionsAsync(string userName, params string[] permissions)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var roles = services.GetRequiredService<RoleManager<IRole>>();
            var role = new Role { RoleName = userName + "Role" };
            await roles.CreateAsync(role);

            foreach (var permission in permissions.Append("AccessAdminPanel"))
            {
                await roles.AddClaimAsync(role, new Claim(Permission.ClaimType, permission));
            }

            await OrchardTestHost.CreateUserAsync(services, userName, role.RoleName);
        });

    private Task<string> CreatePricedAgreementAsync(string name)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var agreements = services.GetRequiredService<IAgreementManager>();
            var agreement = await agreements.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            agreement.Name = name;
            agreement.Status = AgreementStatus.Active;
            agreement.StartDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-1));
            agreement.Currency = "USD";
            agreement.Entitlements = [new AgreementEntitlement { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }];
            await agreements.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

    private static ILocator Repeater(SitePage page, string addButton)
        => page.Page.Locator("[data-repeater]").Filter(new() { Has = page.Page.GetByRole(AriaRole.Button, new() { Name = addButton }) });

    private static async Task AddRowAsync(SitePage page, ILocator repeater, string addButton)
    {
        var button = repeater.GetByRole(AriaRole.Button, new() { Name = addButton });
        await button.ScrollIntoViewIfNeededAsync();
        await button.ClickAsync();
    }

    private static async Task CheckAsync(SitePage page, string name, string screenshot)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(screenshot);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private async Task<string> CreateAccountWithMemberAsync(string suffix, string memberName)
    {
        var memberId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => OrchardTestHost.CreateUserAsync(services, memberName));

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);

            account.DisplayText = "Contoso " + suffix;
            account.Apply(new AccountMembersPart
            {
                Members = [new AccountMember { UserId = memberId, UserName = memberName, Email = memberName + "@example.com", Role = AccountMemberRole.Member }],
            });

            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });
    }

    private Task<Agreement> FindAgreementAsync(string accountId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            (await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken))
                .SingleOrDefault(agreement => agreement.AccountId == accountId));
}
