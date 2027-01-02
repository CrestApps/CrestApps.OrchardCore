using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Recipes;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Tests.TenantHierarchy.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// What a child tenant may use: how its plan is stored, who changes it and what is refused.
/// </summary>
public sealed class ChildTenantPlanTests
{
    private const string Automation = "Subscriptions";

    private static readonly HierarchyActor _actor = new(null, "Subscription: s1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Plan_WrittenToTheSettingsOfAChild_ReadsBackTheSame()
    {
        // Arrange
        var child = TestShellSettings.Child("child", TestShellSettings.Parent("firm"));
        var plan = FullPlan();

        // Act
        TenantHierarchySettingsWriter.WritePlan(child, plan);
        var read = child.GetChildTenantPlan();

        // Assert
        Assert.True(ChildTenantPlan.AreSame(plan, read));
        Assert.Equal("starter-id", child["FeatureProfile"]);
        Assert.Equal(500, read.Limits["Learners.Month"]);
    }

    [Fact]
    public void Plan_Replaced_LeavesNothingOfTheOldOne()
    {
        // Arrange
        var child = TestShellSettings.Child("child", TestShellSettings.Parent("firm"));
        TenantHierarchySettingsWriter.WritePlan(child, FullPlan());

        // Act
        TenantHierarchySettingsWriter.WritePlan(child, new ChildTenantPlan { Name = "Pro", Limits = { ["Storage"] = 5 } });
        var replaced = child.GetChildTenantPlan();
        TenantHierarchySettingsWriter.WritePlan(child, null);

        // Assert
        Assert.Equal("Pro", replaced.Name);
        Assert.Equal("Storage", Assert.Single(replaced.Limits).Key);
        Assert.Empty(replaced.Exceptions);
        Assert.Null(replaced.FeatureProfile);
        Assert.Null(child.GetChildTenantPlan());
        Assert.True(string.IsNullOrEmpty(child["FeatureProfile"]));
    }

    [Theory]
    [InlineData("starter-id", "starter-id")]
    [InlineData(" STARTER-ID ", "starter-id")]
    [InlineData("starter", "starter-id")]
    [InlineData("Pro", null)]
    [InlineData("starter-id,pro-1", null)]
    [InlineData("gone", null)]
    [InlineData("a,b", null)]
    [InlineData("", null)]
    public void Profile_IsFoundByIdOrName_OnlyWhenItIsClear(string value, string expected)
    {
        // Arrange: two profiles have the same name, and the identifier of one can't be written to a setting.
        TenantFeatureProfile[] known = [new("starter-id", "Starter"), new("pro-1", "Pro"), new("pro-2", "Pro"), new("a,b", "Broken")];

        // Act
        var found = FeatureProfileNames.Resolve(value, known);

        // Assert
        Assert.Equal(expected, found?.Id);
    }

    [Theory]
    [InlineData("Learners:Month", 5, false)]
    [InlineData("1st", 5, false)]
    [InlineData("Storage", -1, false)]
    [InlineData("Storage", 0, true)]
    [InlineData("Emails.Day", 5, true)]
    public void Limit_HasAKindThatFitsAKey_AndIsNotNegative(string kind, long limit, bool expected)
        => Assert.Equal(expected, ChildTenantPlanRules.IsValid(new ChildTenantPlan { Limits = { [kind] = limit } }));

    [Fact]
    public void Exception_NeedsAReasonAndAnEnd()
    {
        // Arrange
        var plan = FullPlan();
        var noReason = FullPlan();
        noReason.Exceptions[0].Reason = null;
        var noEnd = FullPlan();
        noEnd.Exceptions[0].EndsOn = default;

        // Assert
        Assert.True(ChildTenantPlanRules.IsValid(plan));
        Assert.False(ChildTenantPlanRules.IsValid(noReason));
        Assert.False(ChildTenantPlanRules.IsValid(noEnd));
    }

    [Fact]
    public async Task SetPlan_RecordsWhatChanged_AndDoesNothingTwice()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        await harness.AddChildAsync("north");
        harness.Features.Add(new ChildFeatureInfo { Id = "OrchardCore.Forms", IsEnabled = true, IsOutsidePlan = true });
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();

        // Act
        var first = await manager.SetPlanAsync("entry-north", FullPlan());
        var second = await manager.SetPlanAsync("entry-north", FullPlan());

        // Assert
        Assert.True(first.Result.Succeeded, first.Result.Error);
        Assert.True(first.Changed);
        Assert.False(second.Changed);
        Assert.Equal(["OrchardCore.Forms"], first.FeaturesOutsidePlan);
        Assert.Equal(["plan:entry-north"], harness.BrokerCalls);

        var recorded = Assert.Single(harness.AuditEvents).AuditTrailEventItem;
        Assert.Equal(HierarchyAuditEventNames.PlanChanged, recorded.Name);
        Assert.Contains("Basic (Starter)", recorded.Details, StringComparison.Ordinal);
        Assert.Contains("OrchardCore.Forms", recorded.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SetPlan_WithAProfileThatIsNotAllowed_ChangesNothing()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        await harness.AddChildAsync("north");
        await using var services = harness.Build();

        // Act
        var refused = await services.GetRequiredService<ChildTenantManager>().SetPlanAsync("entry-north", new ChildTenantPlan { Name = "Pro", FeatureProfile = "pro" });

        // Assert
        Assert.False(refused.Result.Succeeded);
        Assert.Null((await harness.EntryStore.FindByEntryIdAsync("entry-north")).Plan);
        Assert.Empty(harness.AuditEvents);
    }

    [Fact]
    public async Task ManagedPlan_IsChangedOnlyByItsModule()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        await harness.AddChildAsync("north");
        await using var services = harness.Build();
        var provisioner = services.GetRequiredService<IChildTenantProvisioner>();
        var target = new ChildTenantTarget("north", default(RecordRef));
        var plan = FullPlan();
        plan.ManagedBy = Automation;
        await provisioner.EnsurePlanAsync(target, plan, _actor, Token);

        // Act
        var byPerson = await services.GetRequiredService<ChildTenantManager>().SetPlanAsync("entry-north", null);
        var byModule = await provisioner.EnsurePlanAsync(target, new ChildTenantPlan { Name = "Pro", ManagedBy = Automation }, _actor, Token);

        // Assert
        Assert.False(byPerson.Result.Succeeded);
        Assert.Contains(Automation, byPerson.Result.Error, StringComparison.Ordinal);
        Assert.True(byModule.Succeeded, byModule.GetError());
        Assert.Equal("Pro", (await harness.EntryStore.FindByEntryIdAsync("entry-north")).Plan.Name);
    }

    [Fact]
    public async Task Create_ChecksThePlan_AndKeepsIt()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        await using var services = harness.Build();
        var provisioner = services.GetRequiredService<IChildTenantProvisioner>();
        var request = new CreateChildTenantRequest { DisplayName = "South", Slug = "south", RecipeName = "Retail", CreationKey = "checkout:1", Plan = new ChildTenantPlan { FeatureProfile = "pro" } };

        // Act
        var check = await provisioner.CheckAsync(request, Token);
        var refused = await provisioner.EnsureCreatedAsync(request, _actor, Token);
        request.Plan = FullPlan();
        var created = await provisioner.EnsureCreatedAsync(request, _actor, Token);

        // Assert
        Assert.Equal([nameof(ChildTenantPlan.FeatureProfile)], check.Errors.Keys);
        Assert.False(refused.Result.Succeeded);
        Assert.True(created.Result.Succeeded, created.Result.Error);
        Assert.True(ChildTenantPlan.AreSame(FullPlan(), Assert.Single(await harness.EntryStore.ListAsync()).Plan));
    }

    [Fact]
    public void RecipeStep_ReadsWhatItExports()
    {
        // Arrange
        var entry = new ChildTenantEntry { EntryId = "entry-north", Slug = "north", Plan = FullPlan() };

        // Act
        var node = JsonNode.Parse(ChildPlansStep.Export(entry).ToJsonString())["Plan"];
        var isRead = ChildPlansStep.TryRead(node, out var plan);

        // Assert
        Assert.True(isRead);
        Assert.True(ChildTenantPlan.AreSame(entry.Plan, plan));
    }

    [Theory]
    [InlineData("""{ "Limits": { "Storage": "a lot" } }""")]
    [InlineData("""{ "Limits": { "Storage": 1.5 } }""")]
    [InlineData("""{ "Exceptions": [ { "Kind": "Storage", "Limit": 5, "EndsOn": "soon", "Reason": "Campaign" } ] }""")]
    [InlineData("""{ "Exceptions": [ "Storage" ] }""")]
    [InlineData("\"Starter\"")]
    public void RecipeStep_RefusesAPlanItCanNotRead(string json)
        => Assert.False(ChildPlansStep.TryRead(JsonNode.Parse(json), out _));

    [Fact]
    public async Task Policy_KeepsTheProfilesAParentMayUse()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync(policy => policy.FeatureProfiles = ["starter-id", " starter-id", "pro-1"]);

        // Assert
        Assert.Equal(["starter-id", "pro-1"], harness.Settings.GetParentPolicy().FeatureProfiles);
    }

    private static async Task<ParentToolHarness> CreateHarnessAsync()
    {
        var harness = await ParentToolHarness.CreateAsync();
        harness.FeatureProfiles.Add(new TenantFeatureProfile("starter-id", "Starter"));

        return harness;
    }

    private static ChildTenantPlan FullPlan()
        => new()
        {
            PlanId = "plan-1",
            PlanVersionId = "version-3",
            Name = "Basic",
            FeatureProfile = "starter-id",
            Limits = { ["Learners.Month"] = 500, ["Storage"] = 10_737_418_240 },
            Exceptions = [new ChildTenantLimitException { Kind = "Learners.Month", Limit = 800, EndsOn = new DateOnly(2027, 1, 31), Reason = "Campaign in January", GrantedBy = "Sam" }],
        };
}
