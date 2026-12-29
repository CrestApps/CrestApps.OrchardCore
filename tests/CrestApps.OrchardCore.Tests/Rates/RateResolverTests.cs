using CrestApps.Core;
using CrestApps.OrchardCore.ExchangeRates.Models;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Rates.Api;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Rates;

/// <summary>
/// The rate resolver on a real store: a stage outside the Billable category bills zero and keeps the cost, a card in
/// another currency converts at the work date's rate, the work date is the local date in the site's time zone, and the
/// API leaves the cost out for callers who may not see costs.
/// </summary>
public sealed class RateResolverTests
{
    [Fact]
    public async Task NonBillableStage_BillZero_CostKept()
    {
        // Arrange: an old pay record still has a currency, which nobody sees or edits any more.
        var doubles = new ResolverDoubles();

        doubles.Categories.Add(new TimeCategory { ItemId = "cat-billable", Name = "Billable", Code = "BILLABLE" });
        doubles.AddStaff("staff-1", new StaffPayRates { Currency = "EUR", HourlyCost = 42.5m });

        await using var kit = await RatesKit.CreateAsync(doubles.Register);
        var role = await kit.AddRoleAsync("TECH", "Technician");

        kit.AddStage("stage-internal", "Internal");
        kit.AddStage("stage-remote", "Remote support").CategoryIds.Add("cat-billable");
        await kit.AddCardAsync(card =>
        {
            card.Status = RateCardStatus.Active;
            card.Lines = [new RateLine { WorkRoleId = role.ItemId, Kind = RateLineKind.Fixed, Value = 150m }];
        });

        // Act
        var internalWork = await ResolveAsync(kit, new RateRequest { Date = new DateOnly(2026, 12, 1), WorkRoleId = role.ItemId, TimeStageId = "stage-internal", StaffMemberId = "staff-1" });
        var billedWork = await ResolveAsync(kit, new RateRequest { Date = new DateOnly(2026, 12, 1), WorkRoleId = role.ItemId, TimeStageId = "stage-remote", StaffMemberId = "staff-1" });

        // Assert
        Assert.False(internalWork.Billable);
        Assert.Equal(new RateAmount(0m, "USD"), internalWork.BillRate);
        Assert.Equal(new RateAmount(42.5m, "USD"), internalWork.CostRate);
        Assert.True(billedWork.Billable);
        Assert.Equal(new RateAmount(150m, "USD"), billedWork.BillRate);
        Assert.Equal(new RateAmount(42.5m, "USD"), billedWork.CostRate);
    }

    [Fact]
    public async Task WorkWithoutRole_PricedAsTheStaffDefaultRole()
    {
        // Arrange
        var doubles = new ResolverDoubles();

        await using var kit = await RatesKit.CreateAsync(doubles.Register);
        var role = await kit.AddRoleAsync("ENG", "Senior Engineer");

        doubles.AddStaff("staff-1", new StaffPayRates { Currency = "USD", HourlyCost = 60m });
        doubles.Staff["staff-1"].Put(new StaffWorkRole { DefaultWorkRoleId = role.ItemId });
        await kit.AddCardAsync(card =>
        {
            card.DefaultRate = 100m;
            card.Status = RateCardStatus.Active;
            card.Lines = [new RateLine { WorkRoleId = role.ItemId, Kind = RateLineKind.Fixed, Value = 220m }];
        });

        // Act
        var result = await ResolveAsync(kit, new RateRequest { Date = new DateOnly(2026, 12, 1), StaffMemberId = "staff-1" });

        // Assert
        Assert.Equal(new RateAmount(220m, "USD"), result.BillRate);
    }

    [Fact]
    public async Task ForeignCurrency_ConvertedOnWorkDate()
    {
        // Arrange
        var doubles = new ResolverDoubles();

        doubles.Rates.Add(("EUR", "USD", new DateOnly(2026, 11, 30), 1.0500m));
        doubles.Rates.Add(("EUR", "USD", new DateOnly(2026, 12, 1), 1.0850m));
        doubles.Rates.Add(("EUR", "USD", new DateOnly(2026, 12, 2), 1.2000m));

        await using var kit = await RatesKit.CreateAsync(doubles.Register);
        var card = await kit.AddCardAsync(card =>
        {
            card.Currency = "EUR";
            card.DefaultRate = 100m;
            card.Status = RateCardStatus.Active;
        });

        // Act
        var result = await ResolveAsync(kit, new RateRequest { Date = new DateOnly(2026, 12, 1), Currency = "USD" });

        // Assert
        Assert.Equal(new RateAmount(108.50m, "USD"), result.BillRate);
        Assert.Equal(new RateAmount(100m, "EUR"), result.Unconverted);
        Assert.Equal(1.0850m, result.ExchangeRate);
        Assert.Equal(card.ItemId, result.SourceCardId);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("EUR", null, 90)]
    [InlineData("JPY", "USD", 100)]
    public async Task CardsInSeveralCurrencies_AreChosenByThePreferredOne_WithoutConversion(string first, string second, int? expected)
    {
        // Arrange: default cards in dollars and euros, and no exchange rate.
        await using var kit = await RatesKit.CreateAsync(new ResolverDoubles().Register);
        await kit.AddCardAsync(card => (card.Currency, card.DefaultRate, card.Status) = ("USD", 100m, RateCardStatus.Active));
        await kit.AddCardAsync(card => (card.Currency, card.DefaultRate, card.Status) = ("EUR", 90m, RateCardStatus.Active));
        var request = new RateRequest { Date = new DateOnly(2026, 12, 1) };
        request.PreferredCurrencies.Add(first);
        request.PreferredCurrencies.Add(second);

        // Act
        var result = await ResolveAsync(kit, request);

        // Assert: with nothing to choose by, the caller is still asked for a currency.
        Assert.Equal(expected, (int?)result.BillRate?.Amount);
        Assert.Equal(expected is null ? RatesConstants.Errors.CurrencyRequired : null, result.Error);
    }

    [Fact]
    public async Task ThePreferredCurrency_DoesNotConvertACustomersOwnCard()
    {
        // Arrange: the customer's card is in euros; the site prefers dollars, and no exchange rate is known.
        await using var kit = await RatesKit.CreateAsync(new ResolverDoubles().Register);
        await kit.AddCardAsync(card =>
        {
            card.ScopeKind = RatesConstants.ScopeKinds.Party;
            card.Scope = new RecordRef("Account", "acc-1");
            card.Currency = "EUR";
            card.DefaultRate = 80m;
            card.Status = RateCardStatus.Active;
        });
        var request = new RateRequest { Date = new DateOnly(2026, 12, 1), Party = new RecordRef("Account", "acc-1") };
        request.PreferredCurrencies.Add("USD");

        // Act
        var result = await ResolveAsync(kit, request);

        // Assert
        Assert.Equal(new RateAmount(80m, "EUR"), result.BillRate);
    }

    [Fact]
    public async Task EffectiveDate_LocalDateInNewYork()
    {
        // Arrange
        var doubles = new ResolverDoubles();

        await using var kit = await RatesKit.CreateAsync(doubles.Register);
        var november = await kit.AddCardAsync(card =>
        {
            card.Name = "November";
            card.EffectiveFrom = new DateOnly(2026, 11, 1);
            card.EffectiveTo = new DateOnly(2026, 11, 30);
            card.DefaultRate = 100m;
            card.Status = RateCardStatus.Active;
        });
        await kit.AddCardAsync(card =>
        {
            card.Name = "December";
            card.EffectiveFrom = new DateOnly(2026, 12, 1);
            card.DefaultRate = 200m;
            card.Status = RateCardStatus.Active;
        });

        // Act: 03:30 on 1 December UTC is 22:30 on 30 November in New York, the site's time zone.
        var result = await ResolveAsync(kit, new RateRequest { WorkStartUtc = new DateTime(2026, 12, 1, 3, 30, 0, DateTimeKind.Utc) });

        // Assert
        Assert.Equal(new DateOnly(2026, 11, 30), result.WorkDate);
        Assert.Equal(november.ItemId, result.SourceCardId);
        Assert.Equal(new RateAmount(100m, "USD"), result.BillRate);
    }

    [Fact]
    public async Task Api_WithoutViewCostRates_OmitsCost()
    {
        // Arrange
        var resolver = new Mock<IRateResolver>();

        resolver.Setup(service => service.ResolveAsync(It.IsAny<RateRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new RateResolution
            {
                WorkDate = new DateOnly(2026, 12, 1),
                BillRate = new RateAmount(150m, "USD"),
                SourceKind = RatesConstants.SourceKinds.RateCard,
                SourceCardId = "card-1",
                CostRate = new RateAmount(42.5m, "USD"),
            });

        var context = new DefaultHttpContext { User = TestSecurity.User("pat") };
        var query = new RateResolveQuery { Date = "2026-12-01", WorkRole = "role-tech", StaffMember = "staff-1" };

        // Act
        var withoutCost = await RatesApiEndpoints.ResolveAsync(query, context, TestSecurity.Granting(RatesPermissions.ViewBillRates), resolver.Object);
        var withCost = await RatesApiEndpoints.ResolveAsync(query, context, TestSecurity.Granting(RatesPermissions.ViewBillRates, RatesPermissions.ViewCostRates), resolver.Object);
        var refused = await RatesApiEndpoints.ResolveAsync(query, context, TestSecurity.Granting(RatesPermissions.ViewCostRates), resolver.Object);

        // Assert
        var body = Assert.IsType<Ok<Dictionary<string, object>>>(withoutCost).Value;

        Assert.False(body.ContainsKey("costRate"));
        Assert.True(body.ContainsKey("billRate"));
        Assert.True(Assert.IsType<Ok<Dictionary<string, object>>>(withCost).Value.ContainsKey("costRate"));
        Assert.Equal(StatusCodes.Status403Forbidden, Assert.IsType<ProblemHttpResult>(refused).StatusCode);
    }

    [Fact]
    public async Task ScopeAddedByAModule_IsWalkedInItsOrder()
    {
        // Arrange: a module registers a Region scope between agreements and parties; the north region's card prices
        // 175.00, the account's 160.00 and the default 150.00.
        var doubles = new ResolverDoubles();

        await using var kit = await RatesKit.CreateAsync(services =>
        {
            doubles.Register(services);
            services.AddRateScope<RegionScope>("Region", LocalizationSource.Create<RateResolverTests>("Region"), RateScopeOrders.Agreement + 50);
        });
        await kit.AddCardAsync(card =>
        {
            card.Status = RateCardStatus.Active;
            card.DefaultRate = 150m;
        });
        await kit.AddCardAsync(card =>
        {
            card.Status = RateCardStatus.Active;
            card.ScopeKind = RatesConstants.ScopeKinds.Party;
            card.Scope = new RecordRef("Account", "acc-1");
            card.DefaultRate = 160m;
        });
        await kit.AddCardAsync(card =>
        {
            card.Status = RateCardStatus.Active;
            card.ScopeKind = "Region";
            card.Scope = new RecordRef("Region", "north");
            card.DefaultRate = 175m;
        });

        var request = new RateRequest { Date = new DateOnly(2026, 12, 1), Party = new RecordRef("Account", "acc-1") };
        request.Scopes["Region"] = new RecordRef("Region", "north");

        // Act
        var inRegion = await ResolveAsync(kit, request);
        var outside = await ResolveAsync(kit, new RateRequest { Date = new DateOnly(2026, 12, 1), Party = new RecordRef("Account", "acc-1") });

        // Assert
        Assert.Equal(new RateAmount(175m, "USD"), inRegion.BillRate);
        Assert.Equal(new RateAmount(160m, "USD"), outside.BillRate);
    }

    private static Task<RateResolution> ResolveAsync(RatesKit kit, RateRequest request)
        => kit.Harness.RunAsync(services => services.GetRequiredService<IRateResolver>().ResolveAsync(request), commit: false);

    /// <summary>
    /// The resolver's outside services: exchange rates, Time Tracker categories, staff and the site's time zone.
    /// </summary>
    private sealed class ResolverDoubles
    {
        public List<(string From, string To, DateOnly Date, decimal Rate)> Rates { get; } = [];

        public List<TimeCategory> Categories { get; } = [];

        public Dictionary<string, StaffMember> Staff { get; } = new(StringComparer.Ordinal);

        public void AddStaff(string id, StaffPayRates pay)
        {
            var member = new StaffMember { ItemId = id, DisplayName = id };

            member.Put(pay);
            Staff[id] = member;
        }

        public void Register(IServiceCollection services)
        {
            var exchange = new Mock<IExchangeRateService>();

            exchange.Setup(service => service.GetBaseCurrencyAsync(It.IsAny<CancellationToken>())).ReturnsAsync("USD");
            exchange.Setup(service => service.GetRateAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string from, string to, DateOnly date, CancellationToken _) =>
                    Rates.Where(rate => rate.From == from && rate.To == to && rate.Date <= date)
                        .OrderByDescending(rate => rate.Date)
                        .Select(rate => new ExchangeRateQuote(rate.Rate, rate.Date, "test"))
                        .FirstOrDefault());

            var categories = new Mock<ITimeCategoryManager>();

            categories.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>()))
                .Returns(() => ValueTask.FromResult<IEnumerable<TimeCategory>>(Categories.ToList()));

            var staff = new Mock<IStaffMemberManager>();

            staff.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns((string id, CancellationToken _) => ValueTask.FromResult(id is not null && Staff.TryGetValue(id, out var member) ? member : null));

            var zone = new Mock<ITimeZone>();

            zone.SetupGet(value => value.TimeZoneId).Returns("America/New_York");

            var localClock = new Mock<ILocalClock>();

            localClock.Setup(clock => clock.GetLocalTimeZoneAsync()).ReturnsAsync(zone.Object);

            services.AddSingleton(exchange.Object);
            services.AddSingleton(categories.Object);
            services.AddSingleton(staff.Object);
            services.AddSingleton(localClock.Object);
        }
    }

    private sealed class RegionScope : IRateScopeProvider
    {
        public string ScopeKind => "Region";

        public Task<IReadOnlyList<RateScopeChoice>> SearchAsync(string text, int count, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RateScopeChoice>>([new RateScopeChoice(new RecordRef("Region", "north"), "North")]);

        public Task<string> GetDisplayTextAsync(RecordRef scope, CancellationToken cancellationToken = default)
            => Task.FromResult(scope.Id == "north" ? "North" : null);
    }
}
