using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// An agreement that renews by a proposal never renews by itself: what its renewal would be can be asked without making it,
/// and the renewal the client signed is linked to it once.
/// </summary>
public sealed class AgreementRenewalByProposalTests
{
    [Fact]
    public async Task ItNeverRenewsByItself_AndPreparingARenewalSavesNothing()
    {
        // Arrange: a year to 30 November 2026; today is 16 November, then 2 December.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);

        // Act
        var prepared = await RunAsync(kit, renewals => renewals.PrepareRenewalAsync(agreement.ItemId));
        kit.Now = AgreementsTests.Noon.AddDays(16);
        var renewed = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementRenewalService>().RenewDueAsync());
        var all = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync()).Count(), commit: false);

        // Assert
        Assert.True(prepared.Succeeded, string.Join(" ", prepared.Errors));
        Assert.Equal((new DateOnly(2026, 12, 1), 82.5m, agreement.ItemId), (prepared.Created.StartDate, Assert.Single(prepared.Created.Additions).UnitPrice, prepared.Created.ParentAgreementId));
        Assert.Equal((0, 1), (renewed, all));
    }

    [Fact]
    public async Task TheSignedRenewal_IsLinkedOnce_AndNoOtherReplacesIt()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);
        var signed = (await RunAsync(kit, renewals => renewals.PrepareRenewalAsync(agreement.ItemId))).Created;
        var other = (await RunAsync(kit, renewals => renewals.PrepareRenewalAsync(agreement.ItemId))).Created;
        var elsewhere = (await RunAsync(kit, renewals => renewals.PrepareRenewalAsync(agreement.ItemId))).Created;
        elsewhere.AccountId = "acc-other";

        // Act
        var wrongAccount = await RunAsync(kit, renewals => renewals.RenewWithAsync(agreement.ItemId, elsewhere));
        var first = await RunAsync(kit, renewals => renewals.RenewWithAsync(agreement.ItemId, signed));
        var again = await RunAsync(kit, renewals => renewals.RenewWithAsync(agreement.ItemId, signed));
        var second = await RunAsync(kit, renewals => renewals.RenewWithAsync(agreement.ItemId, other));
        var stored = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync()).ToList(), commit: false);

        // Assert
        Assert.False(wrongAccount.Succeeded);
        Assert.True(first.Succeeded && again.Succeeded, string.Join(" ", first.Errors.Concat(again.Errors)));
        Assert.Equal(signed.ItemId, again.Created.ItemId);
        Assert.False(second.Succeeded);
        Assert.Equal(2, stored.Count);
        Assert.Equal(signed.ItemId, stored.Single(item => item.ItemId == agreement.ItemId).RenewedById);
        var renewal = stored.Single(item => item.ItemId == signed.ItemId);
        Assert.Equal((agreement.ItemId, 2, AgreementStatus.Active), (renewal.ParentAgreementId, renewal.VersionNumber, renewal.Status));
    }

    [Fact]
    public async Task ARenewalThatStaffCanceled_IsNotMadeAgain_WhenItIsAskedForAgain()
    {
        // Arrange: saved, and canceled before it started, so the agreement before it can be renewed again.
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await CreateAsync(kit);
        var signed = (await RunAsync(kit, renewals => renewals.PrepareRenewalAsync(agreement.ItemId))).Created;
        var first = await RunAsync(kit, renewals => renewals.RenewWithAsync(agreement.ItemId, signed));
        var canceled = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(signed.ItemId, AgreementAction.Cancel));

        // Act
        var again = await RunAsync(kit, renewals => renewals.RenewWithAsync(agreement.ItemId, signed));
        var stored = await kit.Harness.RunAsync(async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync()).ToList(), commit: false);

        // Assert
        Assert.True(first.Succeeded && canceled.Succeeded && again.Succeeded, string.Join(" ", first.Errors.Concat(canceled.Errors).Concat(again.Errors)));
        Assert.Equal((signed.ItemId, AgreementStatus.Canceled), (again.Created.ItemId, again.Created.Status));
        Assert.Equal(2, stored.Count);
        Assert.Equal(AgreementStatus.Canceled, stored.Single(item => item.ItemId == signed.ItemId).Status);
        Assert.True(string.IsNullOrEmpty(stored.Single(item => item.ItemId == agreement.ItemId).RenewedById));
    }

    [Fact]
    public async Task ItRenewsOneWayOnly()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();

        // Act
        var validation = await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync();
            agreement.Name = "Managed services";
            agreement.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, ByProposal = true };

            return await manager.ValidateAsync(agreement);
        }, commit: false);

        // Assert
        Assert.Contains(validation.Errors, error => error.MemberNames.Contains(nameof(Agreement.RenewalPolicy)));
    }

    private static Task<Agreement> CreateAsync(AgreementsTests.Kit kit)
        => kit.CreateAsync(item =>
        {
            item.Name = "Managed services";
            item.AccountId = "acc-1";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2025, 12, 1);
            item.EndDate = new DateOnly(2026, 11, 30);
            item.Kind = AgreementKinds.RecurringService;
            item.RenewalPolicy = new AgreementRenewalPolicy { ByProposal = true, UpliftPercent = 10 };
            item.Additions = [new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m }];
        });

    private static Task<AgreementCommandResult> RunAsync(AgreementsTests.Kit kit, Func<IAgreementRenewalService, Task<AgreementCommandResult>> command)
        => kit.Harness.RunAsync(services => command(services.GetRequiredService<IAgreementRenewalService>()));
}
