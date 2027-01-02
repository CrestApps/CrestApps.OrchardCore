using CrestApps.OrchardCore.SiteLimits;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Tests.TenantHierarchy.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// How much a child tenant may use: who changes it, and limits that are higher for a while.
/// </summary>
public sealed class ChildTenantLimitsTests
{
    private static readonly DateOnly _today = new(2027, 1, 15);
    private static readonly HierarchyActor _actor = new(null, "Subscription: s1");

    [Fact]
    public async Task Limits_AreReplaced_AndTheActivityLogTellsHow()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        var id = (await harness.AddChildAsync("north")).EntryId;
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();
        await manager.SetLimitsAsync(id, new Dictionary<string, long> { ["Staff"] = 5, ["Storage"] = 9 });

        // Act
        var result = await manager.SetLimitsAsync(id, new Dictionary<string, long> { ["Staff"] = 8 });

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(8, Assert.Single((await harness.EntryStore.FindByEntryIdAsync(id)).Plan.Limits).Value);
        Assert.Contains("Staff: 5 → 8; Storage: 9 → no limit", harness.AuditEvents[^1].AuditTrailEventItem.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APlanAModuleManages_KeepsItsLimits_ButCanHaveAHigherOneForAWhile()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        var id = (await harness.AddChildAsync("north")).EntryId;
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();
        await manager.SetPlanAsync(id, Managed(5));

        // Act
        var changed = await manager.SetLimitsAsync(id, new Dictionary<string, long> { ["Staff"] = 500 });
        var raised = await manager.RaiseLimitAsync(id, Higher(20, _today.AddDays(30)), _today);
        var planChange = await services.GetRequiredService<IChildTenantProvisioner>().EnsurePlanAsync(new ChildTenantTarget("north", default), Managed(6), _actor, TestContext.Current.CancellationToken);

        // Assert: the module changed its plan, and what the operator promised still holds.
        var plan = (await harness.EntryStore.FindByEntryIdAsync(id)).Plan;

        Assert.False(changed.Succeeded);
        Assert.True(raised.Succeeded, raised.Error);
        Assert.True(planChange.Succeeded, planChange.GetError());
        Assert.Equal(6, plan.Limits["Staff"]);
        Assert.Equal(20, Assert.Single(plan.Exceptions).Limit);
    }

    [Theory]
    [InlineData("Storage", 20, 1, "Campaign")]
    [InlineData("Staff", 5, 1, "Campaign")]
    [InlineData("Staff", 20, -1, "Campaign")]
    [InlineData("Staff", 20, 1, " ")]
    public async Task AHigherLimit_NeedsALimitOfThePlan_ADayToCome_AndAReason(string kind, long limit, int days, string reason)
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        var id = (await harness.AddChildAsync("north")).EntryId;
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();
        await manager.SetPlanAsync(id, Managed(5));

        // Act
        var result = await manager.RaiseLimitAsync(id, new ChildTenantLimitException { Kind = kind, Limit = limit, EndsOn = _today.AddDays(days), Reason = reason }, _today);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty((await harness.EntryStore.FindByEntryIdAsync(id)).Plan.Exceptions);
    }

    [Fact]
    public async Task AHigherLimit_ReplacesTheOneBefore_AndCanBeEnded()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        var id = (await harness.AddChildAsync("north")).EntryId;
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();
        await manager.SetPlanAsync(id, Managed(5));
        await manager.RaiseLimitAsync(id, Higher(20, _today), _today);

        // Act
        await manager.RaiseLimitAsync(id, Higher(30, _today.AddDays(9)), _today);
        var replaced = (await harness.EntryStore.FindByEntryIdAsync(id)).Plan.Exceptions.ToArray();
        var ended = await manager.EndRaisedLimitAsync(id, "staff");
        var again = await manager.EndRaisedLimitAsync(id, "staff");

        // Assert
        Assert.Equal(30, Assert.Single(replaced).Limit);
        Assert.True(ended.Succeeded, ended.Error);
        Assert.False(again.Succeeded);
        Assert.Empty((await harness.EntryStore.FindByEntryIdAsync(id)).Plan.Exceptions);
    }

    [Fact]
    public void AChildWithAPlan_AlwaysHasSiteLimits()
    {
        // Arrange
        var child = TestShellSettings.Child("child", TestShellSettings.Parent("firm"));

        // Act
        TenantHierarchySettingsWriter.WritePlan(child, Managed(5));
        var with = TenantHierarchySettingsWriter.GetAlwaysEnabledFeatures(child);
        TenantHierarchySettingsWriter.WritePlan(child, null);
        var without = TenantHierarchySettingsWriter.GetAlwaysEnabledFeatures(child);

        // Assert
        Assert.Contains(SiteLimitsConstants.Feature, with);
        Assert.DoesNotContain(SiteLimitsConstants.Feature, without);
    }

    private static ChildTenantPlan Managed(long staff)
        => new() { Name = "Starter", ManagedBy = "Subscriptions", Limits = { ["Staff"] = staff } };

    private static ChildTenantLimitException Higher(long limit, DateOnly endsOn)
        => new() { Kind = "Staff", Limit = limit, EndsOn = endsOn, Reason = "Campaign", GrantedBy = "operator" };
}
