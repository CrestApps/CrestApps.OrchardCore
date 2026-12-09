using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.AI;
using CrestApps.OrchardCore.Checkout.Core;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Checkout.AI;

/// <summary>
/// The checkout tools of the follow-up to PR 1334 (issue #1412, group B1): the signed-in buyer's saved cards are listed
/// from the kept cards and the providers' wallets without a card number or provider reference, and only their own can be
/// made the default or removed; one coupon code is issued with its discount link; and a shopper's code is checked, with
/// the guesses limited, before its discount link is given.
/// </summary>
public sealed class CommerceFollowUpB1CheckoutToolTests
{
    private const string StripeReference = "pm_1SECRETREFERENCE";

    private static readonly DateTime _now = new(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);

    private readonly List<CustomerPaymentMethod> _kept =
    [
        Kept("kept-1", AgentToolTestContext.UserId, "visa", "4242", isDefault: true, reference: "pm_kept_one"),
        Kept("kept-2", AgentToolTestContext.UserId, "mastercard", "5555", isDefault: false, reference: StripeReference + "2"),
        Kept("kept-other", "user-2", "amex", "0005", isDefault: true, reference: "pm_other"),
    ];

    private readonly FakeWallet _wallet = new();
    private readonly Mock<ICouponStore> _coupons = new();
    private readonly Mock<IPaymentAttemptLimiter> _limiter = new();
    private readonly List<(Coupon Coupon, int Count, string Prefix, int? Uses)> _generated = [];

    public CommerceFollowUpB1CheckoutToolTests()
    {
        _wallet.Cards.Add(new WalletPaymentMethod { PaymentMethodReference = StripeReference, Brand = "visa", Last4 = "1881", ExpirationMonth = 4, ExpirationYear = 2030 });
        _wallet.Cards.Add(new WalletPaymentMethod { PaymentMethodReference = StripeReference + "2", Brand = "mastercard", Last4 = "5555", ExpirationMonth = 1, ExpirationYear = 2031 });

        var spring = new Coupon { ItemId = "spring", Code = "SPRING15", Kind = CouponKind.Percentage, Percentage = 15m, IsEnabled = true, Description = "15% off" };
        var off = new Coupon { ItemId = "off", Code = "OLD", Kind = CouponKind.Percentage, Percentage = 5m, IsEnabled = false };

        _coupons.Setup(store => store.FindByIdAsync("spring", It.IsAny<CancellationToken>())).ReturnsAsync(spring);
        _coupons.Setup(store => store.FindByIdAsync("off", It.IsAny<CancellationToken>())).ReturnsAsync(off);
        _coupons.Setup(store => store.GetByCodeAsync("SPRING15", It.IsAny<CancellationToken>())).ReturnsAsync(spring);
        _coupons.Setup(store => store.GetByCodeAsync("OLD", It.IsAny<CancellationToken>())).ReturnsAsync(off);
        _coupons.Setup(store => store.GenerateCodesAsync(It.IsAny<Coupon>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .Callback((Coupon coupon, int count, string prefix, int? uses, CancellationToken _) => _generated.Add((coupon, count, prefix, uses)))
            .ReturnsAsync((Coupon coupon, int count, string prefix, int? uses, CancellationToken _) => (IReadOnlyList<CouponCode>)[new CouponCode { ItemId = "g-1", CouponId = coupon.ItemId, Code = (prefix ?? string.Empty) + "X7K2Q9", MaxRedemptions = uses }]);
        _limiter.Setup(limiter => limiter.AcquireAsync(It.IsAny<string>(), It.IsAny<string>())).ReturnsAsync(true);
    }

    [Theory]
    [InlineData(ListMyPaymentMethodsTool.TheName)]
    [InlineData(UpdateMyPaymentMethodTool.TheName)]
    [InlineData(IssueCouponCodeTool.TheName)]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        // Act
        var result = await InvokeAsync(toolName, Build(signedIn: false), Arguments(toolName));

        // Assert
        Assert.Equal(CheckoutAIToolBase.NotAllowedMessage, result);
        Assert.Empty(_wallet.Removed);
        Assert.Empty(_generated);
    }

    [Fact]
    public async Task IssueCouponCode_NeedsManageCoupons()
    {
        // Arrange
        var services = Build(authorize: (asked, _) => asked.Name != CheckoutPermissions.ManageCoupons.Name);

        // Act
        var result = await InvokeAsync(IssueCouponCodeTool.TheName, services, new() { ["couponId"] = "spring" });

        // Assert
        Assert.Equal(CheckoutAIToolBase.NotAllowedMessage, result);
        Assert.Equal(CheckoutPermissions.ManageCoupons.Name, Assert.Single(services.GetRequiredService<FakeAuthorizationService>().Checks).Permission);
        Assert.Empty(_generated);
    }

    [Fact]
    public async Task ListMyPaymentMethods_ListsTheCallersCards_WithoutANumberOrReference()
    {
        // Act
        var result = await InvokeAsync(ListMyPaymentMethodsTool.TheName, Build(), []);

        // Assert
        var items = AgentToolTestContext.ReadJson(result).GetProperty("items").EnumerateArray().ToArray();

        Assert.Equal(3, items.Length);
        Assert.Equal("kept-1", items[0].GetProperty("id").GetString());
        Assert.True(items[0].GetProperty("isDefault").GetBoolean());
        Assert.Equal("4242", items[0].GetProperty("last4").GetString());
        Assert.Equal(AccountPaymentMethods.WalletKind, items[2].GetProperty("kind").GetString());
        Assert.Equal("1881", items[2].GetProperty("last4").GetString());
        Assert.Equal("04/2030", items[2].GetProperty("expires").GetString());
        Assert.DoesNotContain("pm_", result, StringComparison.Ordinal);
        Assert.DoesNotContain("0005", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateMyPaymentMethod_MakesAKeptCardTheDefault_AndRemovesAWalletCard()
    {
        // Arrange
        var services = Build();
        var walletId = AgentToolTestContext.ReadJson(await InvokeAsync(ListMyPaymentMethodsTool.TheName, services, []))
            .GetProperty("items").EnumerateArray().Single(item => item.GetProperty("kind").GetString() == AccountPaymentMethods.WalletKind)
            .GetProperty("id").GetString();

        // Act
        var madeDefault = await InvokeAsync(UpdateMyPaymentMethodTool.TheName, services, new() { ["id"] = "kept-2", ["action"] = "makeDefault" });
        var walletDefault = await InvokeAsync(UpdateMyPaymentMethodTool.TheName, services, new() { ["id"] = walletId, ["action"] = "makeDefault" });
        var removed = await InvokeAsync(UpdateMyPaymentMethodTool.TheName, services, new() { ["id"] = walletId, ["action"] = "remove" });

        // Assert
        Assert.True(AgentToolTestContext.ReadJson(madeDefault).GetProperty("isDefault").GetBoolean());
        Assert.True(_kept.Single(card => card.ItemId == "kept-2").IsDefault);
        Assert.False(_kept.Single(card => card.ItemId == "kept-1").IsDefault);
        Assert.StartsWith("Nothing was changed: only a card kept for automatic payments can be the default.", walletDefault, StringComparison.Ordinal);
        Assert.True(AgentToolTestContext.ReadJson(removed).GetProperty("removed").GetBoolean());
        Assert.Equal(StripeReference, Assert.Single(_wallet.Removed));
        Assert.DoesNotContain("pm_", removed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateMyPaymentMethod_TreatsSomeoneElsesCardAsNotFound()
    {
        // Act
        var result = await InvokeAsync(UpdateMyPaymentMethodTool.TheName, Build(), new() { ["id"] = "kept-other", ["action"] = "remove" });
        var madeDefault = await InvokeAsync(UpdateMyPaymentMethodTool.TheName, Build(), new() { ["id"] = "kept-other", ["action"] = "makeDefault" });

        // Assert
        Assert.Equal("Nothing was changed: you have no saved card with the id 'kept-other'. Use listMyPaymentMethods to find it.", result);
        Assert.Equal(result, madeDefault);
        Assert.Contains(_kept, card => card.ItemId == "kept-other" && card.IsDefault);
        Assert.Empty(_wallet.Removed);
    }

    [Fact]
    public async Task IssueCouponCode_IssuesOneCodeForOneUse_WithItsDiscountLink()
    {
        // Act
        var result = await InvokeAsync(IssueCouponCodeTool.TheName, Build(), new() { ["couponId"] = "spring", ["prefix"] = "sorry-" });
        var disabled = await InvokeAsync(IssueCouponCodeTool.TheName, Build(), new() { ["couponId"] = "off" });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var generated = Assert.Single(_generated);

        Assert.Equal(1, generated.Count);
        Assert.Equal(1, generated.Uses);
        Assert.Equal("SORRY-", generated.Prefix);
        Assert.Equal("SORRY-X7K2Q9", json.GetProperty("code").GetString());
        Assert.EndsWith("/discount/SORRY-X7K2Q9", json.GetProperty("discountLink").GetString(), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was issued: coupon OLD can't be used", disabled, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetStoreDiscountLink_ForAGuest_GivesTheLinkOfAUsableCode_Only()
    {
        // Arrange
        var services = Build(signedIn: false);

        // Act
        var result = await InvokeAsync(GetStoreDiscountLinkTool.TheName, services, new() { ["code"] = "SPRING15", ["redirect"] = "/products" });
        var disabled = await InvokeAsync(GetStoreDiscountLinkTool.TheName, services, new() { ["code"] = "OLD" });
        var unknown = await InvokeAsync(GetStoreDiscountLinkTool.TheName, services, new() { ["code"] = "GUESS1" });
        var offSite = await InvokeAsync(GetStoreDiscountLinkTool.TheName, services, new() { ["code"] = "SPRING15", ["redirect"] = "//evil.example.com" });

        // Assert
        Assert.EndsWith("/discount/SPRING15?redirect=%2Fproducts", AgentToolTestContext.ReadJson(result).GetProperty("link").GetString(), StringComparison.Ordinal);
        Assert.Equal("The code OLD isn't available.", disabled);
        Assert.Equal("The code GUESS1 isn't available.", unknown);
        Assert.StartsWith("Nothing was found: redirect must be a page of this store", offSite, StringComparison.Ordinal);
        _limiter.Verify(limiter => limiter.AcquireAsync(GetStoreDiscountLinkTool.LimitScope, It.IsAny<string>()), Times.Exactly(3));
    }

    [Fact]
    public async Task GetStoreDiscountLink_AnswersUnavailable_WhenTheGuessesRanOut()
    {
        // Arrange
        _limiter.Setup(limiter => limiter.AcquireAsync(GetStoreDiscountLinkTool.LimitScope, It.IsAny<string>())).ReturnsAsync(false);

        // Act
        var result = await InvokeAsync(GetStoreDiscountLinkTool.TheName, Build(signedIn: false), new() { ["code"] = "SPRING15" });

        // Assert
        Assert.Equal("The code SPRING15 isn't available.", result);
        _coupons.Verify(store => store.GetByCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static Dictionary<string, object> Arguments(string toolName)
        => toolName switch
        {
            UpdateMyPaymentMethodTool.TheName => new() { ["id"] = "kept-1", ["action"] = "remove" },
            IssueCouponCodeTool.TheName => new() { ["couponId"] = "spring" },
            _ => [],
        };

    private static CustomerPaymentMethod Kept(string id, string ownerId, string brand, string last4, bool isDefault, string reference)
        => new()
        {
            ItemId = id,
            OwnerId = ownerId,
            IsDefault = isDefault,
            CreatedUtc = _now.AddDays(-30),
            PaymentMethod = new SavedPaymentMethod
            {
                ProviderKey = "stripe",
                CustomerReference = "cus_SECRET",
                PaymentMethodReference = reference,
                Brand = brand,
                Last4 = last4,
                ExpirationMonth = 12,
                ExpirationYear = 2030,
            },
        };

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);
        var kept = new Mock<ISavedPaymentMethodStore>();

        kept.Setup(store => store.ListAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string ownerId, CancellationToken _) => (IReadOnlyList<CustomerPaymentMethod>)[.. _kept.Where(card => card.OwnerId == ownerId).OrderByDescending(card => card.IsDefault)]);
        kept.Setup(store => store.FindAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string ownerId, string id, CancellationToken _) => _kept.FirstOrDefault(card => card.OwnerId == ownerId && card.ItemId == id));
        kept.Setup(store => store.SetDefaultAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string ownerId, string id, CancellationToken _) =>
            {
                if (!_kept.Any(card => card.OwnerId == ownerId && card.ItemId == id))
                {
                    return false;
                }

                foreach (var card in _kept.Where(card => card.OwnerId == ownerId))
                {
                    card.IsDefault = card.ItemId == id;
                }

                return true;
            });
        kept.Setup(store => store.RemoveAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string ownerId, string id, CancellationToken _) => _kept.RemoveAll(card => card.OwnerId == ownerId && card.ItemId == id) > 0);

        services.AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == _now));
        services.AddSingleton(kept.Object);
        services.AddSingleton<IWalletPaymentMethodSource>(_wallet);
        services.AddSingleton(_coupons.Object);
        services.AddSingleton(_limiter.Object);
        services.AddSingleton(new CouponEditor(_coupons.Object, new PassThroughStringLocalizer<CouponEditor>()));
        services.AddSingleton(Mock.Of<YesSqlSession>());
        services.AddSingleton<CheckoutToolScope>();

        return services.BuildServiceProvider();
    }

    private static Task<string> InvokeAsync(string toolName, IServiceProvider services, Dictionary<string, object> arguments)
    {
        AIFunction tool = toolName switch
        {
            ListMyPaymentMethodsTool.TheName => new ListMyPaymentMethodsTool(),
            UpdateMyPaymentMethodTool.TheName => new UpdateMyPaymentMethodTool(),
            IssueCouponCodeTool.TheName => new IssueCouponCodeTool(),
            _ => new GetStoreDiscountLinkTool(),
        };

        return AgentToolTestContext.InvokeAsync(tool, services, arguments);
    }

    // A provider's wallet of the signed-in buyer's cards: it answers only for the buyer it holds them for.
    private sealed class FakeWallet : IWalletPaymentMethodSource
    {
        public List<WalletPaymentMethod> Cards { get; } = [];

        public List<string> Removed { get; } = [];

        public string ProviderKey => "stripe";

        public Task<IReadOnlyList<WalletPaymentMethod>> ListAsync(string userId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<WalletPaymentMethod>>(userId == AgentToolTestContext.UserId ? [.. Cards] : []);

        public Task<bool> RemoveAsync(string userId, string paymentMethodReference, CancellationToken cancellationToken = default)
        {
            if (userId != AgentToolTestContext.UserId || Cards.RemoveAll(card => card.PaymentMethodReference == paymentMethodReference) == 0)
            {
                return Task.FromResult(false);
            }

            Removed.Add(paymentMethodReference);

            return Task.FromResult(true);
        }
    }
}
