using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Billing;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Drivers;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.ViewModels;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// The Agreements Billing bridge posts overage (WP06-T09): the overage of each closed Hours period becomes one billable
/// item at the overage rate, keyed by its source, so posting twice makes it once; an open period posts nothing.
/// </summary>
public sealed class AgreementBillingOverageTests
{
    [Fact]
    public async Task Overage_ItemOnce()
    {
        // Arrange (10 hours a month at 150.00 an hour past them; October used 11.5 hours, November is still open)
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Monthly";
            item.Status = AgreementStatus.Active;
            item.AccountId = "contoso";
            item.Currency = "USD";
            item.TimeZoneId = "America/New_York";
            item.StartDate = new DateOnly(2026, 10, 1);
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }];
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 10, 10, 15, 0, 0, DateTimeKind.Utc), 690));
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc), 700));
        var items = new Dictionary<string, BillableItem>(StringComparer.Ordinal);
        var manager = new Mock<IBillableItemManager>();
        manager.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string id, CancellationToken _) => items.GetValueOrDefault(id));
        manager.Setup(value => value.NewAsync(It.IsAny<System.Text.Json.Nodes.JsonNode>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => new BillableItem());
        manager.Setup(value => value.ValidateAsync(It.IsAny<BillableItem>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ValidationResultDetails());
        manager.Setup(value => value.CreateAsync(It.IsAny<BillableItem>(), It.IsAny<CancellationToken>())).Callback((BillableItem item, CancellationToken _) => items[item.ItemId] = item).Returns(ValueTask.CompletedTask);

        // Act
        var posted = new List<int>();

        for (var run = 0; run < 2; run++)
        {
            posted.Add(await kit.Harness.RunAsync(services => new AgreementBillingService(
                services.GetRequiredService<IAgreementManager>(),
                Mock.Of<IRecurringPlanManager>(),
                Mock.Of<IRecurringPlanService>(),
                manager.Object,
                Mock.Of<IInvoiceManager>(),
                services.GetRequiredService<IAgreementBalanceService>(),
                [],
                [],
                services.GetRequiredService<IDistributedLock>(),
                services.GetRequiredService<global::YesSql.ISession>(),
                services.GetRequiredService<IClock>(),
                NullLogger<AgreementBillingService>.Instance).PostBillableAsync(agreement.ItemId)));
        }

        // Assert
        Assert.Equal([1, 0], posted);
        var item = Assert.Single(items.Values);
        Assert.Equal((1.5m, 150m, "USD", DocumentLineKind.Time), (item.Quantity, item.UnitCost, item.Currency, item.Kind));
        Assert.Equal(new DateOnly(2026, 10, 31), item.Date);
        Assert.Equal(AgreementBillingService.ItemIdOf($"overage:{agreement.ItemId}:h:2026-10-01"), item.ItemId);
    }

    [Fact]
    public async Task LastPeriodOverage_PostedWhenTheAgreementExpires()
    {
        // Arrange (October only, 10 hours at 150.00 an hour past them, 11.5 hours used; the lifecycle runs on 1 November
        // and expires it, after which the billing task never reads it again)
        var items = new Dictionary<string, BillableItem>(StringComparer.Ordinal);
        var billableItems = BillableItems(items);
        ShellContext shell = null;
        var shellHost = new Mock<IShellHost>();
        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(shell));

        await using var kit = await AgreementsTests.Kit.CreateAsync(services =>
        {
            services.AddSingleton(shellHost.Object);
            services.AddSingleton(billableItems.Object);
            services.AddSingleton(Mock.Of<IRecurringPlanManager>());
            services.AddSingleton(Mock.Of<IRecurringPlanService>());
            services.AddSingleton(Mock.Of<IInvoiceManager>());
            services.AddScoped<AgreementBillingService>();
            services.AddScoped<IAgreementObserver, AgreementBillingObserver>();
        });
        shell = new ShellContext { Settings = new ShellSettings { Name = "Default" }, ServiceProvider = kit.Harness.Services };

        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "October";
            item.Status = AgreementStatus.Active;
            item.AccountId = "contoso";
            item.Currency = "USD";
            item.TimeZoneId = "UTC";
            item.StartDate = new DateOnly(2026, 10, 1);
            item.EndDate = new DateOnly(2026, 10, 31);
            item.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }];
        });
        kit.Usage.Add((agreement.ItemId, new DateTime(2026, 10, 10, 15, 0, 0, DateTimeKind.Utc), 690));
        kit.Now = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);

        // Act: the lifecycle task's run, in a shell scope as a background task has.
        await new ShellScope(shell).UsingAsync(async scope =>
        {
            await scope.ServiceProvider.GetRequiredService<AgreementLifecycle>().RunAsync(TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<global::YesSql.ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        });
        var stored = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId).AsTask(), commit: false);

        // Assert
        Assert.Equal(AgreementStatus.Expired, stored.Status);
        var item = Assert.Single(items.Values);
        Assert.Equal((1.5m, 150m, new DateOnly(2026, 10, 31)), (item.Quantity, item.UnitCost, item.Date));
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)), (item.PeriodStart.Value, item.PeriodEnd.Value));
    }

    [Fact]
    public void EntitlementsEditor_SetsTheOverageRateOfHoursOnly()
    {
        // Arrange: a new hours row and a new incidents row, both with a rate, and an hours row whose rate is cleared.
        var stored = new AgreementEntitlement { Id = "old", Kind = EntitlementKind.Hours, Amount = 600, OverageRate = 120m };
        var rows = new[]
        {
            new EntitlementRowViewModel { Kind = EntitlementKind.Hours, Amount = 10, OverageRate = 150m },
            new EntitlementRowViewModel { Kind = EntitlementKind.Incidents, Amount = 5, OverageRate = 80m },
            new EntitlementRowViewModel { Id = "old", Kind = EntitlementKind.Hours, Amount = 10, OverageRate = null },
        };

        // Act
        var entitlements = AgreementEntitlementRows.Apply([stored], rows, purchasedUtc: null);
        var row = AgreementEntitlementRows.ToRow(entitlements[0]);

        // Assert
        Assert.Equal([150m, null, null], entitlements.Select(entitlement => entitlement.OverageRate));
        Assert.Equal(150m, row.OverageRate);
    }

    private static Mock<IBillableItemManager> BillableItems(Dictionary<string, BillableItem> items)
    {
        var manager = new Mock<IBillableItemManager>();
        manager.Setup(value => value.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync((string id, CancellationToken _) => items.GetValueOrDefault(id));
        manager.Setup(value => value.NewAsync(It.IsAny<System.Text.Json.Nodes.JsonNode>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => new BillableItem());
        manager.Setup(value => value.ValidateAsync(It.IsAny<BillableItem>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ValidationResultDetails());
        manager.Setup(value => value.CreateAsync(It.IsAny<BillableItem>(), It.IsAny<CancellationToken>())).Callback((BillableItem item, CancellationToken _) => items[item.ItemId] = item).Returns(ValueTask.CompletedTask);

        return manager;
    }
}
