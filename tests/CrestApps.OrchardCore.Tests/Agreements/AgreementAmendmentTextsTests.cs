using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.AuditTrail;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Tests.Agreements;

/// <summary>
/// An amendment says what changed in words: a module describes its own part of the agreement, and when none does, the
/// amendment says that other terms changed. What a part holds is never shown; the amendment keeps it before and after.
/// </summary>
public sealed class AgreementAmendmentTextsTests
{
    [Fact]
    public async Task APartNobodyDescribes_IsToldWithoutItsData()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();

        // Act
        var (amendment, all, withoutMoney) = await AmendAsync(kit);

        // Assert
        Assert.Equal(["Other terms changed."], all);
        Assert.Equal(all, withoutMoney);
        Assert.Contains("policy-9", amendment.After, StringComparison.Ordinal);
        Assert.DoesNotContain("policy-9", amendment.Before, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APartItsModuleDescribes_IsToldInItsWords_WithoutMoneyForSomeoneWhoCantSeeIt()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddAgreementPartDescriber<TermsDescriber>());

        // Act
        var (_, all, withoutMoney) = await AmendAsync(kit);

        // Assert
        Assert.Equal(["Service level: none → policy-9", "Fee: 100 → 120"], all);
        Assert.Equal(["Service level: none → policy-9"], withoutMoney);
    }

    [Fact]
    public async Task ADescriberThatFails_OrSaysNothing_LeavesTheGeneralText()
    {
        // Arrange
        await using var failing = await AgreementsTests.Kit.CreateAsync(services => services.AddAgreementPartDescriber<FailingDescriber>());
        await using var silent = await AgreementsTests.Kit.CreateAsync(services => services.AddAgreementPartDescriber<SilentDescriber>());

        // Act & Assert
        Assert.Equal(["Other terms changed."], (await AmendAsync(failing)).All);
        Assert.Equal(["Other terms changed."], (await AmendAsync(silent)).All);
    }

    [Fact]
    public async Task TheAgreementsOwnTerms_AreNeverToldAsData()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();

        // Act: rules, which have no names, and a policy where there was none.
        var (_, all, _) = await AmendAsync(kit, item =>
        {
            item.CoverageRules = [new CoverageRule { Include = true, SubjectFilters = [new CoverageSubjectFilter { Kind = "Desk", Values = ["it"] }] }];
            item.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12 };
        });

        // Assert
        Assert.Contains("CoverageRules changed", all);
        Assert.Contains("RenewalPolicy: TermMonths: none → 12", all);
        Assert.DoesNotContain(all, text => text.Contains('{', StringComparison.Ordinal));
    }

    // Hours without a rate aren't billed and are told of; at a rate of zero they are free.
    [Theory]
    [InlineData(null, 0)]
    [InlineData(0, null)]
    public async Task AnOverageRateOfZero_IsNotTheSameAsNone(int? was, int? becomes)
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync();
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 11, 1);
            item.Currency = "USD";
            item.Entitlements = [new() { Id = "h", Name = "Support hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Month, OverageRate = was }];
        });

        // Act (as the editor saves it, without saying why)
        await kit.Harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var edited = await manager.FindByIdAsync(agreement.ItemId, TestContext.Current.CancellationToken);
            edited.Entitlements[0].OverageRate = becomes;
            await manager.UpdateAsync(edited, cancellationToken: TestContext.Current.CancellationToken);

            return true;
        });
        var amendments = await kit.Harness.RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(agreement.ItemId, TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.StartsWith("Entitlements: Support hours: OverageRate: ", Assert.Single(Assert.Single(amendments).Changes), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheAuditTrail_KeepsTheSameWords_WithoutMoney()
    {
        // Arrange
        await using var kit = await AgreementsTests.Kit.CreateAsync(services => services.AddAgreementPartDescriber<TermsDescriber>());
        var (amendment, _, _) = await AmendAsync(kit);
        var trail = new Mock<IAuditTrailManager>();
        AgreementAuditData recorded = null;
        trail.Setup(manager => manager.RecordEventAsync(It.IsAny<AuditTrailContext<AgreementAuditData>>()))
            .Callback<AuditTrailContext<AgreementAuditData>>(context => recorded = context.AuditTrailEventItem)
            .Returns(Task.CompletedTask);

        // Act
        await kit.Harness.RunAsync(async services =>
        {
            await new AgreementAuditTrailHandler(trail.Object, Mock.Of<IHttpContextAccessor>(), services).OnAmendedAsync(new Agreement { ItemId = amendment.AgreementId }, amendment, TestContext.Current.CancellationToken);

            return true;
        }, commit: false);

        // Assert
        Assert.Equal("Service level: none → policy-9", recorded.Changes);
        Assert.Equal($"{amendment.ItemId} #1", recorded.Detail);
    }

    private static async Task<(AgreementAmendment Amendment, IReadOnlyList<string> All, IReadOnlyList<string> WithoutMoney)> AmendAsync(AgreementsTests.Kit kit, Action<Agreement> change = null)
    {
        var agreement = await kit.CreateAsync(item =>
        {
            item.Name = "Support";
            item.Status = AgreementStatus.Active;
            item.StartDate = new DateOnly(2026, 11, 1);
        });
        change ??= item => item.Put(new TicketAgreementTerms { ServiceLevelPolicyId = "policy-9" });
        var amended = await AgreementPeriodsTests.AmendAsync(kit, agreement.ItemId, change);
        Assert.True(amended.Succeeded, string.Join(" ", amended.Errors));

        return await kit.Harness.RunAsync(async services =>
        {
            var amendments = services.GetRequiredService<IAgreementAmendmentService>();
            var amendment = Assert.Single(await amendments.ListAsync(agreement.ItemId, TestContext.Current.CancellationToken));

            return (amendment, await amendments.DescribeAsync(amendment, includeMoney: true, TestContext.Current.CancellationToken), await amendments.DescribeAsync(amendment, includeMoney: false, TestContext.Current.CancellationToken));
        }, commit: false);
    }

    private sealed class TermsDescriber : IAgreementPartDescriber
    {
        public string PartName => nameof(TicketAgreementTerms);

        public Task<IReadOnlyList<AgreementPartChange>> DescribeAsync(Agreement before, Agreement after, CancellationToken cancellationToken = default)
        {
            var was = before.TryGet<TicketAgreementTerms>(out var from) ? from.ServiceLevelPolicyId : "none";
            var now = after.TryGet<TicketAgreementTerms>(out var to) ? to.ServiceLevelPolicyId : "none";

            return Task.FromResult<IReadOnlyList<AgreementPartChange>>([new AgreementPartChange($"Service level: {was} → {now}"), new AgreementPartChange("Fee: 100 → 120", IsMoney: true)]);
        }
    }

    private sealed class FailingDescriber : IAgreementPartDescriber
    {
        public string PartName => nameof(TicketAgreementTerms);

        public Task<IReadOnlyList<AgreementPartChange>> DescribeAsync(Agreement before, Agreement after, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Broken");
    }

    private sealed class SilentDescriber : IAgreementPartDescriber
    {
        public string PartName => nameof(TicketAgreementTerms);

        public Task<IReadOnlyList<AgreementPartChange>> DescribeAsync(Agreement before, Agreement after, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<AgreementPartChange>>([]);
    }
}
