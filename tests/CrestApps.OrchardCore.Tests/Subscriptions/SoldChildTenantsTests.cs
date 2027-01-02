using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using Moq;
using OrchardCore.Environment.Shell;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

public sealed class SoldChildTenantsTests
{
    private readonly Mock<IChildTenantProvisioner> _provisioner = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void OnlyTheDefaultTenantAndAParent_CanSellSites()
    {
        var parent = Create();
        var defaultTenant = new SoldChildTenants([_provisioner.Object], new ShellSettings().AsDefaultShell());
        var ordinary = new SoldChildTenants([], new ShellSettings { Name = "shop" });

        Assert.Equal((true, true), (parent.CanSell, parent.IsAvailable));
        Assert.Equal((true, false), (defaultTenant.CanSell, defaultTenant.IsAvailable));
        Assert.Equal((false, false), (ordinary.CanSell, ordinary.IsAvailable));
    }

    [Theory]
    [InlineData(nameof(CreateChildTenantRequest.Slug), TenantPurchaseErrorCode.AddressRefused)]
    [InlineData(nameof(CreateChildTenantRequest.RecipeName), TenantPurchaseErrorCode.RecipeNotAllowed)]
    [InlineData(nameof(ChildTenantPlan.FeatureProfile), TenantPurchaseErrorCode.FeatureProfileNotFound)]
    [InlineData(nameof(ParentTenantPolicy.MaxChildren), TenantPurchaseErrorCode.StoreFull)]
    public async Task WhatThePolicyRefuses_IsToldToTheBuyer(string key, TenantPurchaseErrorCode code)
    {
        SetCheck(new() { [key] = "No." });

        var error = Assert.Single(await Create().ValidateAsync(new TenantPurchaseRequest { TenantName = "riverside", RecipeName = "Blank" }, [], Token));

        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task AnAddressThatWasBoughtAndNotBuiltYet_IsTaken()
    {
        SetCheck([]);
        var request = new TenantPurchaseRequest { TenantName = "riverside" };

        Assert.Empty(await Create().ValidateAsync(request, [new TenantProvisioningJob { TenantName = "hillside" }], Token));
        Assert.Equal(TenantPurchaseErrorCode.NameTaken, Assert.Single(await Create().ValidateAsync(request, [new TenantProvisioningJob { TenantName = "Riverside" }], Token)).Code);
        Assert.Equal(TenantPurchaseErrorCode.NameRequired, Assert.Single(await Create().ValidateAsync(new TenantPurchaseRequest(), [], Token)).Code);
    }

    [Fact]
    public async Task ASiteOfARefusedRequest_WaitsForAPerson_AndABusyOneIsTriedAgain()
    {
        var job = new TenantProvisioningJob { CheckoutSessionId = "checkout", TenantName = "riverside", AdminEmail = "pat@example.com" };
        _provisioner
            .SetupSequence(provisioner => provisioner.EnsureCreatedAsync(It.IsAny<CreateChildTenantRequest>(), It.IsAny<HierarchyActor>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new EnsureChildTenantResult(TenantHierarchyResult.Failure("Taken."), null, false))
            .ReturnsAsync(new EnsureChildTenantResult(TenantHierarchyResult.Failure("The database did not answer."), new ChildTenantEntry(), false));

        Assert.Equal(("Taken.", ProvisioningNext.WaitForPerson), await Create().BuildAsync(job, null, Token));
        Assert.Equal(("The database did not answer.", ProvisioningNext.Retry), await Create().BuildAsync(job, null, Token));
        _provisioner.Verify(provisioner => provisioner.EnsureAdministratorInvitedAsync(It.IsAny<string>(), It.IsAny<ChildAdministratorRequest>(), It.IsAny<HierarchyActor>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ASiteWithoutAnAddressForItsInvitation_IsFoundAgainByItsCheckout()
    {
        var found = new ChildTenantInfo { Entry = new ChildTenantEntry { TenantName = "site-1" } };
        _provisioner.Setup(provisioner => provisioner.FindByCreationKeyAsync("Checkout:checkout", It.IsAny<CancellationToken>())).ReturnsAsync(found);

        Assert.Same(found, await Create().FindAsync(new TenantProvisioningJob { CheckoutSessionId = "checkout", TenantName = "riverside" }, Token));
        Assert.Null(await Create().FindAsync(new TenantProvisioningJob { CheckoutSessionId = "other", TenantName = "riverside" }, Token));

        // The tenant named like an address somebody chose is never taken for the one they bought.
        _provisioner.Verify(provisioner => provisioner.FindByTenantNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private SoldChildTenants Create()
        => new([_provisioner.Object], new ShellSettings { Name = "seller" });

    private void SetCheck(Dictionary<string, string> errors)
        => _provisioner
            .Setup(provisioner => provisioner.CheckAsync(It.IsAny<CreateChildTenantRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ChildTenantRequestCheck(errors, "https://riverside.example.com"));
}
