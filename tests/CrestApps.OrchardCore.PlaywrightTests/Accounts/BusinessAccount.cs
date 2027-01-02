using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Accounts;

/// <summary>
/// A business account of one test only, with an admin and a buyer.
/// </summary>
/// <param name="AccountId">The account's content item id.</param>
/// <param name="AdminName">The user name of its admin.</param>
/// <param name="BuyerId">The user id of its buyer.</param>
/// <param name="BuyerName">The user name of its buyer.</param>
internal sealed record BusinessAccount(string AccountId, string AdminName, string BuyerId, string BuyerName)
{
    /// <summary>
    /// Creates the account, its admin and its buyer.
    /// </summary>
    /// <param name="site">The site.</param>
    /// <param name="monthlyBudget">The account's monthly budget.</param>
    /// <param name="tenantName">The tenant it is in, or <see langword="null"/> for the site's Default one.</param>
    public static async Task<BusinessAccount> CreateAsync(SiteFixture site, decimal monthlyBudget = 5000m, string tenantName = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminName = "owner" + suffix;
        var buyerName = "buyer" + suffix;

        return await site.Host.InTenantAsync(tenantName ?? ShellSettings.DefaultShellName, async services =>
        {
            var adminId = await OrchardTestHost.CreateUserAsync(services, adminName);
            var buyerId = await OrchardTestHost.CreateUserAsync(services, buyerName);
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync("Account");

            account.DisplayText = "Fabrikam Ltd";
            account.Apply(new AccountMembersPart
            {
                Members =
                [
                    new AccountMember { UserId = adminId, UserName = adminName, Email = "admin@fabrikam.example", Role = AccountMemberRole.Admin },
                    new AccountMember { UserId = buyerId, UserName = buyerName, Email = "ana@fabrikam.example", Role = AccountMemberRole.Member },
                ],
            });
            account.Apply(new B2BAccountPart { Enabled = true, MonthlyBudget = monthlyBudget });

            await contentManager.CreateAsync(account, VersionOptions.Published);

            return new BusinessAccount(account.ContentItemId, adminName, buyerId, buyerName);
        });
    }

    /// <summary>
    /// Makes an order of the account's buyer, not stored yet.
    /// </summary>
    /// <param name="number">The start of its number.</param>
    /// <param name="status">Its status.</param>
    /// <param name="price">What it comes to.</param>
    /// <param name="createdUtc">When it was made.</param>
    /// <param name="currency">Its currency.</param>
    public Order CreateOrder(string number, OrderStatus status, decimal price, DateTime createdUtc, string currency = "USD")
        => new()
        {
            ItemId = Guid.NewGuid().ToString("N")[..26],
            OrderNumber = $"{number}-{AccountId[..4]}",
            Status = status,
            AccountId = AccountId,
            UserId = BuyerId,
            CustomerName = "Ana Buyer",
            CustomerEmail = "ana@fabrikam.example",
            Currency = currency,
            CreatedUtc = createdUtc,
            Subtotal = price,
            Lines = [new OrderLine { LineId = "line-1", Title = "Office chair", Quantity = 1, UnitPrice = price, LineTotal = price }],
        };
}
