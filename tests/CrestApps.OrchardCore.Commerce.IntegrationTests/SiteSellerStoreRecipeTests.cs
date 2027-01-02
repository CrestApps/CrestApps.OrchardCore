using System.Net;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A fresh parent tenant after the 'Site seller store' recipe: it sells a site in test mode, and nothing with an example
/// price for real money.
/// </summary>
public sealed class SiteSellerStoreRecipeTests : IClassFixture<SiteSellerStoreRecipeTests.SiteSellerStore>
{
    private readonly SiteSellerStore _store;

    public SiteSellerStoreRecipeTests(SiteSellerStore store)
    {
        _store = store;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AVisitor_FindsThePlansOnTheHomePage_AndBuysASite()
    {
        // Arrange
        using var visitor = await _store.Host.CreateClientAsync(_store.Address, cancellationToken: Token);
        using var customer = await _store.CreateCustomerAsync();

        // Act
        var home = await visitor.GetStringAsync("", Token);
        var plans = await visitor.GetStringAsync("plans", Token);
        var plan = await visitor.GetStringAsync("plans/starter", Token);
        var checkoutId = await ParentStoreFixture.ChooseSiteAsync(customer, "first-site", SellerRecipeFixture.PlanIds[0]);
        var (status, body) = await ParentStoreFixture.BeginPaymentAsync(customer, checkoutId);
        Assert.True(status == HttpStatusCode.OK, body);
        var job = await _store.FinishAsync(customer, checkoutId);
        await _store.RunProvisioningAsync();

        // Assert
        Assert.All(new[] { home, plans }, html => Assert.All(new[] { "Starter", "Standard", "Premium", "$49" }, text => Assert.Contains(text, html, StringComparison.Ordinal)));
        Assert.True(home.IndexOf("Starter", StringComparison.Ordinal) < home.IndexOf("Premium", StringComparison.Ordinal));
        Assert.Contains("3 people on staff", plan, StringComparison.Ordinal);

        var child = await _store.FindChildAsync(job);
        Assert.NotNull(child);
        Assert.Equal((3L, 7L), (child.Entry.Plan.Limits["Staff"], child.Entry.Plan.Limits["BackupKeepDays"]));
    }

    [Fact]
    public async Task APlanWithAnExamplePrice_IsNotSoldForRealMoney_UntilItsPriceIsDecided()
    {
        // Arrange: live payments, with terms that are approved.
        using var customer = await _store.CreateCustomerAsync();
        using var owner = await _store.Host.CreateClientAsync(_store.Address, TestSiteLogin.UserName, cancellationToken: Token);
        await _store.ApproveTermsAsync();
        await _store.SetLivePaymentsAsync(isOn: true);

        try
        {
            // Act
            var guideBefore = await owner.GetStringAsync("Admin/commerce/setup", Token);
            var refused = await ParentStoreFixture.BeginPaymentAsync(customer, await ChooseAsync(customer, 1), payLater: true);
            var testPayment = await ParentStoreFixture.BeginPaymentAsync(customer, await ChooseAsync(customer, 1));
            await DecidePricesAsync();
            var allowed = await ParentStoreFixture.BeginPaymentAsync(customer, await ChooseAsync(customer, 1), payLater: true);
            var guideAfter = await owner.GetStringAsync("Admin/commerce/setup", Token);

            // Assert
            Assert.NotEqual(HttpStatusCode.OK, refused.Status);
            Assert.Contains("decided its price", refused.Body, StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.OK, testPayment.Status);
            Assert.True(allowed.Status == HttpStatusCode.OK, allowed.Body);
            Assert.Contains("3 plans still have an example price.", guideBefore, StringComparison.Ordinal);
            Assert.Contains("3 plans are on sale, at prices you decided.", guideAfter, StringComparison.Ordinal);
        }
        finally
        {
            await _store.SetLivePaymentsAsync(isOn: false);
            await _store.RunSellerRecipeAsync();
        }
    }

    [Fact]
    public async Task TheRolesOfTheConsole_HoldOnlyPermissionsThatExist()
    {
        // Act
        var (roles, known) = await _store.InStoreAsync(async services =>
        {
            var roleService = services.GetRequiredService<IRoleService>();
            var permissions = new List<string>();

            foreach (var provider in services.GetServices<global::OrchardCore.Security.Permissions.IPermissionProvider>())
            {
                permissions.AddRange((await provider.GetPermissionsAsync()).Select(permission => permission.Name));
            }

            var found = new List<(string Name, string[] Claims)>();

            foreach (var name in new[] { "Site operator", "Site support" })
            {
                found.Add((name, [.. (await roleService.GetRoleClaimsAsync(name, Token)).Select(claim => claim.Value)]));
            }

            return (found, permissions);
        });

        // Assert
        Assert.All(roles, role => Assert.Contains("ViewChildTenants", role.Claims));
        Assert.All(roles, role => Assert.Empty(role.Claims.Except(known)));
    }

    private static async Task<string> ChooseAsync(HttpClient customer, int plan)
        => await ParentStoreFixture.ChooseSiteAsync(customer, "site" + Guid.NewGuid().ToString("N")[..8], SellerRecipeFixture.PlanIds[plan]);

    // One price is changed, and the others are kept with the box of the editor.
    private Task DecidePricesAsync()
        => _store.Host.InTenantAsync(ParentStoreFixture.Store, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();

            for (var i = 0; i < SellerRecipeFixture.PlanIds.Length; i++)
            {
                var plan = await contentManager.GetAsync(SellerRecipeFixture.PlanIds[i], VersionOptions.DraftRequired);
                Assert.True(plan.HasPlaceholderPrice());

                if (i == 1)
                {
                    plan.Alter<ProductPart>(part => part.Price = 120);
                }
                else
                {
                    plan.Alter<SubscriptionPart>(part => part.PlaceholderPrice = null);
                }

                await contentManager.UpdateAsync(plan);
                Assert.True(await contentManager.PublishAsync(plan));
                Assert.Null(plan.GetOrCreate<SubscriptionPart>().PlaceholderPrice);
            }
        });

    /// <summary>
    /// A store made by the 'Site seller store' recipe.
    /// </summary>
    public sealed class SiteSellerStore() : SellerRecipeFixture("CrestApps.OrchardCore.Subscriptions", "SiteSellerStore");
}
