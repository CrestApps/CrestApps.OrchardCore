using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using static CrestApps.OrchardCore.Tests.Agreements.AgreementPeriodsTests;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// An agreement with amounts of money says which currency they are in: a new one is refused without it, one stored without
/// it before that was asked saves until its money changes or it comes into force, and an amendment tells an amount with
/// its currency.
/// </summary>
public sealed class AgreementCurrencyTests
{
    [Theory]
    [InlineData("line")]
    [InlineData("money")]
    [InlineData("overage")]
    [InlineData("top-up")]
    [InlineData("milestone")]
    public async Task ANewAgreementWithMoney_NeedsItsCurrency(string term)
    {
        // Arrange
        await using var kit = await CreateKitAsync();

        // Act
        var without = await ValidateAsync(kit, item => Fill(item, term));
        var wrong = await ValidateAsync(kit, item =>
        {
            Fill(item, term);
            item.Currency = "dollars";
        });
        var with = await ValidateAsync(kit, item =>
        {
            Fill(item, term);
            item.Currency = "USD";
        });

        // Assert
        Assert.StartsWith("Enter the currency", Assert.Single(without), StringComparison.Ordinal);
        Assert.StartsWith("The currency is a code of three letters", Assert.Single(wrong), StringComparison.Ordinal);
        Assert.Empty(with);
    }

    [Fact]
    public async Task AnAgreementWithoutMoney_NeedsNoCurrency()
    {
        // Arrange
        await using var kit = await CreateKitAsync();

        // Act & Assert
        Assert.Empty(await ValidateAsync(kit, item => Fill(item, "none")));
    }

    [Theory]
    [InlineData("note", true)]
    [InlineData("suspend", true)]
    [InlineData("described anew", true)]
    [InlineData("removed", true)]
    [InlineData("price", false)]
    [InlineData("another line", false)]
    public async Task OneStoredWithoutACurrency_IsAskedForIt_OnlyWhenItsMoneyChanges(string change, bool saves)
    {
        // Arrange: in force, with a line and no currency, as one saved before it was asked.
        await using var kit = await CreateKitAsync();
        var agreement = await StoreAsync(kit, AgreementStatus.Active);

        // Act
        var result = change == "suspend"
            ? await ApplyAsync(kit, agreement.ItemId)
            : await AmendAsync(kit, agreement.ItemId, item =>
            {
                switch (change)
                {
                    case "note": item.Notes = "Call the front desk first"; break;
                    case "described anew": item.Additions[0].Description = "Laptops"; break;
                    case "removed": item.Additions.Clear(); break;
                    case "price": item.Additions[0].UnitPrice = 30m; break;
                    default: item.Additions.Add(new AgreementAddition { Id = "srv", Description = "Servers", UnitPrice = 25m }); break;
                }
            });

        // Assert
        Assert.True(saves == result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal(saves ? [] : ["Enter the currency of the agreement's recurring lines, prices and other amounts of money, such as USD."], result.Errors);

        static Task<AgreementCommandResult> ApplyAsync(AgreementsTests.Kit kit, string id)
            => kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(id, AgreementAction.Suspend, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(AgreementAction.Activate)]
    [InlineData(AgreementAction.SendForSignature)]
    public async Task ADraftWithoutItsCurrency_DoesNotComeIntoForce(AgreementAction action)
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var agreement = await StoreAsync(kit, AgreementStatus.Draft);

        // Act
        var refused = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, action, TestContext.Current.CancellationToken));
        var stored = await FindAsync(kit, agreement.ItemId);

        // Assert
        Assert.False(refused.Succeeded);
        Assert.StartsWith("Enter the currency", Assert.Single(refused.Errors), StringComparison.Ordinal);
        Assert.Equal(AgreementStatus.Draft, stored.Status);
    }

    [Fact]
    public async Task TakingTheCurrencyAway_IsRefused_AndARenewalWithoutOneIsStillMade()
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var named = await kit.CreateAsync(item =>
        {
            Fill(item, "line");
            item.Status = AgreementStatus.Active;
        });
        var unnamed = await StoreAsync(kit, AgreementStatus.Active, item => item.EndDate = new DateOnly(2026, 11, 30));

        // Act
        var cleared = await AmendAsync(kit, named.ItemId, item => item.Currency = null);
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewAsync(unnamed.ItemId, cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        Assert.StartsWith("Enter the currency", Assert.Single(cleared.Errors), StringComparison.Ordinal);
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
    }

    [Fact]
    public async Task AnAmendment_TellsEachAmountWithItsCurrency()
    {
        // Arrange
        await using var kit = await CreateKitAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            Fill(item, "line");
            item.Status = AgreementStatus.Active;
            item.Entitlements =
            [
                new AgreementEntitlement { Id = "h", Name = "Hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m, TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 60, Price = 100, ValidMonths = 1 } },
                new AgreementEntitlement { Id = "m", Name = "Retainer", Kind = EntitlementKind.Money, Amount = 5000, Period = EntitlementPeriod.Month },
            ];
            item.Milestones = [new AgreementMilestone { Id = "g", Name = "Go live", Amount = 1000 }];
        });

        // Act
        var amended = await AmendAsync(kit, agreement.ItemId, item =>
        {
            item.Additions[0].UnitPrice = 27.5m;
            item.Entitlements[0].OverageRate = 165m;
            item.Entitlements[0].TopUp.Price = 110m;
            item.Entitlements[1].Amount = 6000m;
            item.Milestones[0].Amount = 1200m;
        });
        Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));
        var changes = await kit.Harness.RunAsync(async services =>
        {
            var amendments = services.GetRequiredService<IAgreementAmendmentService>();
            var amendment = Assert.Single(await amendments.ListAsync(agreement.ItemId, TestContext.Current.CancellationToken));

            return (All: await amendments.DescribeAsync(amendment, includeMoney: true, TestContext.Current.CancellationToken), WithoutMoney: await amendments.DescribeAsync(amendment, includeMoney: false, TestContext.Current.CancellationToken));
        }, commit: false);

        // Assert
        Assert.Contains("Additions: Workstations: UnitPrice: 25.00 USD → 27.50 USD", changes.All);
        Assert.Contains("Entitlements: Hours: OverageRate: 150.00 USD → 165.00 USD", changes.All);
        Assert.Contains("Entitlements: Hours: TopUp: Price: 100.00 USD → 110.00 USD", changes.All);
        Assert.Contains("Entitlements: Retainer: Amount: 5,000.00 USD → 6,000.00 USD", changes.All);
        Assert.Contains("Milestones: Go live: Amount: 1,000.00 USD → 1,200.00 USD", changes.All);
        Assert.Equal(["Entitlements: Retainer: Amount: 5,000.00 USD → 6,000.00 USD"], changes.WithoutMoney);
    }

    private static Task<AgreementsTests.Kit> CreateKitAsync()
        => AgreementsTests.Kit.CreateAsync(services => services.AddAgreementBilling(options =>
        {
            options.PricedTopUps = true;
            options.MoneyEntitlements = true;
            options.Milestones = true;
        }));

    private static void Fill(Agreement item, string term)
    {
        item.Name = "Managed services";
        item.StartDate = new DateOnly(2026, 11, 1);
        item.Additions = term == "line" ? [new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 5, UnitPrice = 25m }] : [];
        item.Milestones = term == "milestone" ? [new AgreementMilestone { Id = "g", Name = "Go live", Amount = 1000 }] : [];
        item.Entitlements = term switch
        {
            "money" => [new AgreementEntitlement { Id = "m", Kind = EntitlementKind.Money, Amount = 5000, Period = EntitlementPeriod.Month }],
            "overage" => [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = 150m }],
            "top-up" => [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 60, Price = 100, ValidMonths = 1 } }],
            _ => [],
        };
    }

    private static Task<List<string>> ValidateAsync(AgreementsTests.Kit kit, Action<Agreement> fill)
        => kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            fill(agreement);

            return (await manager.ValidateAsync(agreement, TestContext.Current.CancellationToken)).Errors.Select(error => error.ErrorMessage).ToList();
        }, commit: false);

    // Stored without its rules being asked, as a version of the site before them did.
    private static Task<Agreement> StoreAsync(AgreementsTests.Kit kit, AgreementStatus status, Action<Agreement> configure = null)
        => kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            Fill(agreement, "line");
            agreement.Status = status;
            configure?.Invoke(agreement);
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement;
        });
}
