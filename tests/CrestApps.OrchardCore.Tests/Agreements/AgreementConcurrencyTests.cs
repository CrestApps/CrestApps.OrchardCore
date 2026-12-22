using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// Changes to one agreement at the same time: each command works on the agreement as it is once it has the lock, whoever
/// saves an outdated copy is refused, and observers hear about a change after it is saved, each on its own.
/// </summary>
public sealed class AgreementConcurrencyTests
{
    [Fact]
    public async Task TwoRenewalsAtTheSameTime_MakeOneRenewal()
    {
        // Arrange: both requests have read the agreement before either renews it.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);
        await using var first = kit.Harness.CreateScope();
        await using var second = kit.Harness.CreateScope();
        await first.ServiceProvider.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
        await second.ServiceProvider.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);

        // Act
        var renewed = await first.ServiceProvider.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken);
        var again = await second.ServiceProvider.GetRequiredService<IAgreementRenewalService>().RenewAsync(agreement.ItemId, cancellationToken: TestContext.Current.CancellationToken);
        var all = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync()).ToList(), commit: false);

        // Assert
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        Assert.False(again.Succeeded);
        Assert.Equal(2, all.Count);
        Assert.Equal(renewed.Created.ItemId, all.Single(item => item.ItemId == agreement.ItemId).RenewedById);
    }

    [Fact]
    public async Task ACancelDuringTheHourlyTask_StaysCanceled()
    {
        // Arrange: the agreement is canceled while the task reads its usage.
        AgreementsTests.Kit kit = null;
        string agreementId = null;
        var canceled = false;
        var usage = new Mock<IAgreementUsageProvider>();
        usage.SetupGet(value => value.Name).Returns("Slow");
        usage.Setup(value => value.ListAsync(It.IsAny<Agreement>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Returns(async (Agreement _, DateTime _, DateTime _, CancellationToken _) =>
            {
                if (!canceled)
                {
                    canceled = true;
                    await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreementId, AgreementAction.Cancel));
                }

                return (IReadOnlyList<AgreementUsage>)[];
            });
        kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(usage.Object));
        await using var owner = kit;
        agreementId = (await CreateAsync(kit)).ItemId;

        // Act
        await kit.RunLifecycleAsync();
        var stored = await FindAsync(kit, agreementId);

        // Assert
        Assert.True(canceled);
        Assert.Equal(AgreementStatus.Canceled, stored.Status);
    }

    [Fact]
    public async Task SavingAnOutdatedAgreement_IsRefused()
    {
        // Arrange: the editor has the agreement open while it is suspended.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);
        await using var editor = kit.Harness.CreateScope();
        var manager = editor.ServiceProvider.GetRequiredService<IAgreementManager>();
        var edited = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
        await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreement.ItemId, AgreementAction.Suspend));

        // Act
        edited.Notes = "Changed";
        await manager.UpdateAsync(edited, cancellationToken: TestContext.Current.CancellationToken);
        var save = () => editor.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        // Assert
        await Assert.ThrowsAsync<ConcurrencyException>(save);
        Assert.Equal(AgreementStatus.Paused, (await FindAsync(kit, agreement.ItemId)).Status);
    }

    [Fact]
    public async Task AFailingObserver_StopsNoOther_AndNoticesAreToldOnce_AfterTheSave()
    {
        // Arrange: the first observer always fails; the second notes what was stored when it was told.
        AgreementsTests.Kit kit = null;
        var failing = new Mock<IAgreementObserver>();
        failing.Setup(value => value.OnExpiringAsync(It.IsAny<Agreement>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("Broken"));
        var storedWhenTold = new List<bool>();
        var listening = new Mock<IAgreementObserver>();
        listening.Setup(value => value.OnExpiringAsync(It.IsAny<Agreement>(), It.IsAny<CancellationToken>()))
            .Returns(async (Agreement told, CancellationToken _) => storedWhenTold.Add((await FindAsync(kit, told.ItemId)).ExpiringNotifiedUtc is not null));
        kit = await AgreementsTests.Kit.CreateAsync(services => services.AddSingleton(failing.Object).AddSingleton(listening.Object));
        await using var owner = kit;
        await CreateAsync(kit);

        // Act: the hourly task runs twice.
        await kit.RunLifecycleAsync();
        await kit.RunLifecycleAsync();

        // Assert: told once, though the other observer failed, and only after the save.
        Assert.Equal([true], storedWhenTold);
    }

    [Fact]
    public async Task APricedTopUp_IsNotGranted_WhenNothingCanChargeIt()
    {
        // Arrange (no billing feature is on)
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);
        await kit.Harness.RunAsync(async services =>
        {
            var store = services.GetRequiredService<AgreementStore>();
            var stored = await store.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            stored.Entitlements = [new AgreementEntitlement { Id = "h", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, TopUp = new EntitlementTopUp { ThresholdPercent = 90, Amount = 120, Price = 300m } }];
            await store.UpdateAsync(stored);
        });

        // Act
        var result = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementTopUpService>().TopUpAsync(agreement.ItemId, "h", "request-1"));

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty((await FindAsync(kit, agreement.ItemId)).Entitlements[0].Purchases);
    }

    private static Task<Agreement> CreateAsync(AgreementsTests.Kit kit)
        => kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.Status = AgreementStatus.Active;
            item.AccountId = "contoso";
            item.StartDate = new DateOnly(2025, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Hours = new AgreementHours { Kind = AgreementHoursKind.Block, Hours = 10 };
        });

    private static Task<Agreement> FindAsync(AgreementsTests.Kit kit, string id)
        => kit.Harness.RunAsync(async services => await services.GetRequiredService<IAgreementManager>().FindByIdAsync(id), commit: false);
}
