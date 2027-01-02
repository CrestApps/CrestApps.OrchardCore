using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.ExchangeRates.Models;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// What feeds an agreement's profitability: amounts in other currencies are converted at the rate of their day, and the
/// approved time charged to the agreement is a cost of it, once, on the day it started where the person works.
/// </summary>
public sealed class AgreementProfitabilitySourcesTests
{
    private static readonly DateOnly _from = new(2026, 11, 1);
    private static readonly DateOnly _through = new(2026, 11, 30);

    [Fact]
    public async Task OtherCurrencies_AreConvertedAtTheRateOfTheirDay()
    {
        // Arrange: a euro is 1.10 on the 3rd and 1.20 on the 20th; the yen of October isn't in the period.
        var rates = new Mock<IExchangeRateService>();
        rates.Setup(service => service.GetRateAsync("EUR", "USD", It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string _, DateOnly day, CancellationToken _) => new ExchangeRateQuote(day.Day < 20 ? 1.10m : 1.20m, day, "Test"));
        var service = Service(rates.Object, input =>
        {
            input.Revenue.Add(new ProfitabilityRevenue("Time", new DateOnly(2026, 11, 3), 100m, "EUR", Billed: true));
            input.Revenue.Add(new ProfitabilityRevenue("Time", new DateOnly(2026, 11, 3), 50m, "USD", Billed: true));
            input.Revenue.Add(new ProfitabilityRevenue("Time", new DateOnly(2026, 10, 3), 9000m, "JPY", Billed: true));
            input.Time.Add(new ProfitabilityTime(new DateOnly(2026, 11, 20), 30, 40m, "EUR"));
            input.Expenses.Add(new ProfitabilityExpense(new DateOnly(2026, 11, 20), 10m, "EUR"));
            input.Parts.Add(new ProfitabilityPart(new DateOnly(2026, 11, 3), 2, 5m, "EUR"));
        });

        // Act
        var result = await service.GetAsync("agr", _from, _through, TestContext.Current.CancellationToken);

        // Assert: 110 + 50 against 24 + 12 + 11.
        Assert.Null(result.Error);
        Assert.Equal(("USD", 160m), (result.Currency, result.Revenue));
        Assert.Equal((24m, 12m, 11m, 113m), (result.TimeCost, result.ExpenseCost, result.PartsCost, result.GrossProfit));
    }

    [Fact]
    public async Task ACurrencyWithNoRate_GivesNoFigure()
    {
        // Arrange
        static void Add(AgreementProfitabilityInput input) => input.Expenses.Add(new ProfitabilityExpense(new DateOnly(2026, 11, 20), 10m, "EUR"));

        // Act
        var unknown = await Service(Mock.Of<IExchangeRateService>(), Add).GetAsync("agr", _from, _through, TestContext.Current.CancellationToken);
        var without = await Service(null, Add).GetAsync("agr", _from, _through, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(("currency-mismatch", "currency-mismatch"), (unknown.Error, without.Error));
    }

    [Fact]
    public async Task ApprovedTime_CostsWhatItWasApprovedAt_OnThePersonsDay()
    {
        // Arrange: a person in New York. Late on 31 October there is 1 November in UTC, and late on 30 November there is
        // 1 December in UTC.
        var entries = new List<TimeEntry>
        {
            Entry("october", new DateTime(2026, 11, 1, 3, 0, 0, DateTimeKind.Utc), 60, TimeEntryApprovalState.Posted, 40m),
            Entry("posted", new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc), 90, TimeEntryApprovalState.Posted, 40m),
            Entry("late", new DateTime(2026, 12, 1, 3, 0, 0, DateTimeKind.Utc), 60, TimeEntryApprovalState.Approved, 50m),
            Entry("unpriced", new DateTime(2026, 11, 11, 15, 0, 0, DateTimeKind.Utc), 30, TimeEntryApprovalState.Approved, null),
            Entry("submitted", new DateTime(2026, 11, 12, 15, 0, 0, DateTimeKind.Utc), 60, TimeEntryApprovalState.Submitted, 40m),
        };
        var tracker = new Mock<ITimeTrackerService>();
        tracker.Setup(service => service.ListAsync(It.IsAny<TimeEntryQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((TimeEntryQuery query, CancellationToken _) => [.. entries.Where(entry => query.ChargedTo == entry.ChargedTo && entry.StartUtc < query.ToUtc && entry.EndUtc > query.FromUtc)]);
        var approvals = new Mock<ITimeApprovalService>();
        approvals.Setup(service => service.FindByIdAsync("approval", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TimeApproval { ItemId = "approval", TimeZoneId = "America/New_York", StaffMemberId = "staff" });
        var rates = new Mock<IRateResolver>();
        rates.Setup(resolver => resolver.ResolveAsync(It.Is<RateRequest>(request => request.StaffMemberId == "staff"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RateResolution { CostRate = new RateAmount(48m, "USD") });
        await using var services = new ServiceCollection().AddSingleton(tracker.Object).AddSingleton(approvals.Object).BuildServiceProvider();
        var input = new AgreementProfitabilityInput { Currency = "USD", PeriodStart = _from, PeriodEnd = _through };

        // Act
        await new TimeAgreementProfitabilitySource(
            new Lazy<ITimeTrackerService>(services.GetRequiredService<ITimeTrackerService>),
            new Lazy<ITimeApprovalService>(services.GetRequiredService<ITimeApprovalService>),
            rates.Object).ContributeAsync(new Agreement { ItemId = "agr", Currency = "USD" }, input, TestContext.Current.CancellationToken);
        var result = AgreementProfitabilityCalculator.Calculate(input);

        // Assert: 1.5 h x 40, 1 h x 50 and 0.5 h x 48.
        Assert.Equal([(new DateOnly(2026, 11, 10), 90m), (new DateOnly(2026, 11, 30), 60m), (new DateOnly(2026, 11, 11), 30m)], input.Time.Select(time => (time.Date, time.Minutes)));
        Assert.Equal((134m, 180m), (result.TimeCost, result.Minutes));
    }

    private static AgreementProfitabilityService Service(IExchangeRateService rates, Action<AgreementProfitabilityInput> contribute)
    {
        var agreements = new Mock<IAgreementManager>();
        agreements.Setup(manager => manager.FindByIdAsync("agr", It.IsAny<CancellationToken>())).ReturnsAsync(new Agreement { ItemId = "agr", Currency = "USD" });
        var source = new Mock<IAgreementProfitabilitySource>();
        source.Setup(value => value.ContributeAsync(It.IsAny<Agreement>(), It.IsAny<AgreementProfitabilityInput>(), It.IsAny<CancellationToken>()))
            .Callback((Agreement _, AgreementProfitabilityInput input, CancellationToken _) => contribute(input))
            .Returns(Task.CompletedTask);

        return new AgreementProfitabilityService(agreements.Object, [source.Object], rates);
    }

    private static TimeEntry Entry(string id, DateTime start, int minutes, TimeEntryApprovalState state, decimal? costRate)
    {
        var entry = new TimeEntry
        {
            ItemId = id,
            UserId = "ana",
            StartUtc = start,
            EndUtc = start.AddMinutes(minutes),
            ChargedTo = new RecordRef(AgreementsConstants.RecordKind, "agr"),
            ApprovalId = "approval",
            ApprovalState = state,
        };

        if (costRate is { } cost)
        {
            entry.Put(new RateSnapshot { BillRate = 150m, CostRate = cost, Currency = "USD" });
        }

        return entry;
    }
}
