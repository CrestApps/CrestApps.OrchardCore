using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Tests.TenantHierarchy.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// An automation makes sure of a state: it can repeat a request without creating a second child tenant, continues from
/// a setup that failed, and never guesses which child tenant it was told to change.
/// </summary>
public sealed class ChildTenantAutomationTests
{
    private static readonly HierarchyActor _actor = new(null, "Workflow: Onboarding");
    private static readonly RecordRef _owner = new("Contract", "c1");

    [Fact]
    public async Task Create_CreatesAndSetsUpTheChild_AndRecordsTheAutomation()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await using var services = harness.Build();

        // Act
        var result = await Automation(services).CreateAsync(Request(), _actor);

        // Assert: the signed-in user of the request is not who created it.
        var id = result.Entry.EntryId;

        Assert.True(result.Result.Succeeded, result.Result.Error);
        Assert.True(result.Created);
        Assert.Equal([$"create:{id}", $"setup:{id}"], harness.BrokerCalls);
        Assert.Equal(ChildTenantStatus.Ready, result.Entry.Status);
        Assert.Equal(_owner, result.Entry.Owner);
        Assert.Null(result.Entry.CreatedById);
        Assert.Equal(_actor.UserName, result.Entry.CreatedByName);
        Assert.Equal([HierarchyAuditEventNames.Created, HierarchyAuditEventNames.SetupSucceeded], harness.AuditEvents.Select(item => item.Name));
        Assert.All(harness.AuditEvents, item =>
        {
            Assert.Null(item.UserId);
            Assert.Equal(_actor.UserName, item.UserName);
        });
    }

    [Theory]
    [InlineData("key-1", "key-1", true)]
    [InlineData("key-1", "key-2", true)]
    [InlineData("key-1", "key-1", false)]
    public async Task Create_Repeated_FindsTheChildByItsKeyOrItsOwner(string firstKey, string secondKey, bool hasOwner)
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await using var services = harness.Build();
        var owner = hasOwner ? _owner : default;
        var first = await Automation(services).CreateAsync(Request(firstKey, owner), _actor);

        // Act
        var second = await Automation(services).CreateAsync(Request(secondKey, owner), _actor);

        // Assert
        Assert.True(second.Result.Succeeded, second.Result.Error);
        Assert.False(second.Created);
        Assert.Equal(first.Entry.EntryId, second.Entry.EntryId);
        Assert.Single(await harness.EntryStore.ListAsync());
        Assert.Single(harness.BrokerCalls, call => call.StartsWith("create:", StringComparison.Ordinal));
        Assert.Single(harness.BrokerCalls, call => call.StartsWith("setup:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Create_AtAnAddressOfAnotherOwner_IsRefused()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await using var services = harness.Build();
        await Automation(services).CreateAsync(Request("key-1"), _actor);

        // Act
        var other = await Automation(services).CreateAsync(Request("key-2", new RecordRef("Contract", "c2")), _actor);
        var nobody = await Automation(services).CreateAsync(Request("key-3", default(RecordRef)), _actor);

        // Assert
        Assert.Equal("This address is already in use.", other.Result.Error);
        Assert.Equal("This address is already in use.", nobody.Result.Error);
        Assert.Null(other.Entry);
        Assert.Single(await harness.EntryStore.ListAsync());
    }

    [Fact]
    public async Task Create_WhoseSetupFails_LeavesAFailedChild_ThatARepeatCreatesAgain()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await using var services = harness.Build();
        harness.SetupError = "The recipe failed.";

        // Act
        var failed = await Automation(services).CreateAsync(Request(), _actor);
        var left = Assert.Single(await harness.EntryStore.ListAsync());
        var (leftStatus, leftError) = (left.Status, left.Error);
        harness.SetupError = null;
        var repeated = await Automation(services).CreateAsync(Request(), _actor);

        // Assert
        Assert.Equal("The recipe failed.", failed.Result.Error);
        Assert.Equal(ChildTenantStatus.Failed, leftStatus);
        Assert.Equal("The recipe failed.", leftError);
        Assert.Contains(harness.AuditEvents, item => item.Name == HierarchyAuditEventNames.SetupFailed);
        Assert.True(repeated.Result.Succeeded, repeated.Result.Error);

        var entry = Assert.Single(await harness.EntryStore.ListAsync());
        Assert.Equal(ChildTenantStatus.Ready, entry.Status);
        Assert.Equal(_owner, entry.Owner);
        Assert.Equal("key-1", entry.CreationKey);
        Assert.NotEqual(failed.Entry.EntryId, entry.EntryId);
    }

    [Fact]
    public async Task Create_OfAChildWhoseSetupNeverRan_RunsIt()
    {
        // Arrange: the application stopped between the two steps.
        await using var harness = await ParentToolHarness.CreateAsync();
        var entry = await AddOwnedAsync(harness, "north", ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Uninitialized);
        await using var services = harness.Build();

        // Act
        var result = await Automation(services).CreateAsync(Request(), _actor);

        // Assert
        Assert.True(result.Result.Succeeded, result.Result.Error);
        Assert.False(result.Created);
        Assert.Equal([$"setup:{entry.EntryId}"], harness.BrokerCalls);
    }

    [Fact]
    public async Task Create_OverTheLimitOrWithARecipeThePolicyDoesNotAllow_IsRefused()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync(policy => policy.MaxChildren = 1);
        await harness.AddChildAsync("south");
        await using var services = harness.Build();
        var blocked = Request();
        blocked.RecipeName = "Blog";

        // Act
        var overLimit = await Automation(services).CreateAsync(Request(), _actor);
        var recipe = await Automation(services).CreateAsync(blocked, _actor);

        // Assert
        Assert.Contains("limit of 1", overLimit.Result.Error, StringComparison.Ordinal);
        Assert.Contains("setup recipes", recipe.Result.Error, StringComparison.Ordinal);
        Assert.Empty(harness.BrokerCalls);
    }

    [Fact]
    public async Task Create_ForARecordThatDoesNotExist_IsRefused()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        harness.RecordSources.Add(new TestRecordSource("Contract", ("c1", "Contract 1")));
        await using var services = harness.Build();

        // Act
        var result = await Automation(services).CreateAsync(Request("key-1", new RecordRef("Contract", "gone")), _actor);

        // Assert
        Assert.Contains("Contract:gone", result.Result.Error, StringComparison.Ordinal);
        Assert.Empty(harness.BrokerCalls);
    }

    [Fact]
    public async Task SuspendAndResume_ByOwner_ChangeTheChildOnce()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        var entry = await AddOwnedAsync(harness, "north");
        await harness.AddChildAsync("south");
        await using var services = harness.Build();
        var target = new ChildTenantTarget(null, _owner);

        // Act
        var suspended = await Automation(services).SuspendAsync(target, _actor);
        var again = await Automation(services).SuspendAsync(target, _actor);
        var resumed = await Automation(services).ResumeAsync(target, _actor);
        var running = await Automation(services).ResumeAsync(target, _actor);

        // Assert
        Assert.All([suspended, again, resumed, running], changes => Assert.True(changes.Succeeded, changes.GetError()));
        Assert.Equal([true, false, true, false], new[] { suspended, again, resumed, running }.Select(changes => Assert.Single(changes.Items).Changed));
        Assert.Equal([$"suspend:{entry.EntryId}", $"resume:{entry.EntryId}"], harness.BrokerCalls);
        Assert.Equal([HierarchyAuditEventNames.Suspended, HierarchyAuditEventNames.Resumed], harness.AuditEvents.Select(item => item.Name));
        Assert.All(harness.AuditEvents, item => Assert.Equal(_actor.UserName, item.UserName));
    }

    [Fact]
    public async Task Suspend_OfAnOwnerWithSeveralChildren_ChangesNoneUntilAllAreAskedFor()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north");
        await AddOwnedAsync(harness, "south");
        await harness.AddChildAsync("west");
        await using var services = harness.Build();

        // Act
        var refused = await Automation(services).SuspendAsync(new ChildTenantTarget(null, _owner), _actor);
        var callsAfterRefusal = harness.BrokerCalls.Count;
        var all = await Automation(services).SuspendAsync(new ChildTenantTarget(null, _owner, AllOfOwner: true), _actor);

        // Assert
        Assert.False(refused.Succeeded);
        Assert.Contains("north, south", refused.GetError(), StringComparison.Ordinal);
        Assert.Equal(0, callsAfterRefusal);
        Assert.True(all.Succeeded, all.GetError());
        Assert.Equal(["suspend:entry-north", "suspend:entry-south"], harness.BrokerCalls);
    }

    [Theory]
    [InlineData("north")]
    [InlineData("NORTH")]
    [InlineData("tnorth")]
    [InlineData("entry-north")]
    public async Task Suspend_ByName_FindsTheChildByItsAddressTenantNameOrId(string name)
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north");
        await harness.AddChildAsync("south");
        await using var services = harness.Build();

        // Act
        var changes = await Automation(services).SuspendAsync(new ChildTenantTarget(name, default), _actor);

        // Assert
        Assert.True(changes.Succeeded, changes.GetError());
        Assert.Equal(["suspend:entry-north"], harness.BrokerCalls);
    }

    [Fact]
    public async Task Suspend_OfAChildThatIsNotTheOwners_OrThatDoesNotExist_ChangesNothing()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north");
        await using var services = harness.Build();

        // Act
        var notOwned = await Automation(services).SuspendAsync(new ChildTenantTarget("north", _owner), _actor);
        var displayName = await Automation(services).SuspendAsync(new ChildTenantTarget("North tenant", default), _actor);
        var noChildren = await Automation(services).SuspendAsync(new ChildTenantTarget(null, _owner), _actor);
        var nothing = await Automation(services).SuspendAsync(new ChildTenantTarget(null, default), _actor);

        // Assert
        Assert.All([notOwned, displayName, noChildren, nothing], changes => Assert.False(changes.Succeeded));
        Assert.Contains("does not belong to 'Contract:c1'", notOwned.GetError(), StringComparison.Ordinal);
        Assert.Empty(harness.BrokerCalls);
    }

    [Theory]
    [InlineData(ChildTenantStatus.PendingRemoval, ChildTenantRuntimeState.Suspended, true)]
    [InlineData(ChildTenantStatus.Failed, ChildTenantRuntimeState.Uninitialized, true)]
    [InlineData(ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Uninitialized, false)]
    [InlineData(ChildTenantStatus.Ready, ChildTenantRuntimeState.ChangedByPlatform, false)]
    public async Task AChildThatIsNotInUse_IsNeverChanged(ChildTenantStatus status, ChildTenantRuntimeState state, bool isSuspended)
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north", status, state);
        await using var services = harness.Build();
        var target = new ChildTenantTarget("north", default);

        // Act
        var suspend = await Automation(services).SuspendAsync(target, _actor);
        var resume = await Automation(services).ResumeAsync(target, _actor);

        // Assert
        Assert.Equal(isSuspended, suspend.Succeeded);
        Assert.False(resume.Succeeded);
        Assert.Empty(harness.BrokerCalls);
    }

    [Fact]
    public async Task ARetryByAPerson_KeepsTheOwnerAndTheKey()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north", ChildTenantStatus.Failed, ChildTenantRuntimeState.Uninitialized);
        await using var services = harness.Build();

        // Act
        var (result, entry) = await services.GetRequiredService<ChildTenantManager>().RetryAsync("entry-north");

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(_owner, entry.Owner);
        Assert.Equal("key-1", entry.CreationKey);
    }

    [Fact]
    public async Task SetOwner_IsRecordedOnce_WithTheKindSpelledAsItsModuleDoes()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        harness.RecordSources.Add(new TestRecordSource("Contract", ("c1", "Contract 1")));
        await harness.AddChildAsync("north");
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();

        // Act
        var result = await manager.SetOwnerAsync("entry-north", new RecordRef("contract", "c1"));
        var again = await manager.SetOwnerAsync("entry-north", _owner);
        var missing = await manager.SetOwnerAsync("entry-north", new RecordRef("Contract", "gone"));

        // Assert
        Assert.True(result.Succeeded, result.Error);
        Assert.True(again.Succeeded, again.Error);
        Assert.False(missing.Succeeded);
        Assert.Equal("entry-north", Assert.Single(await harness.EntryStore.ListByOwnerAsync(_owner)).EntryId);
        Assert.Contains("Contract:c1", Assert.Single(harness.AuditEvents).AuditTrailEventItem.Details, StringComparison.Ordinal);
    }

    private static ChildTenantAutomationService Automation(IServiceProvider services)
        => services.GetRequiredService<ChildTenantAutomationService>();

    private static CreateChildTenantRequest Request(string key = "key-1", RecordRef? owner = null)
        => new()
        {
            DisplayName = "North",
            Slug = "north",
            RecipeName = "Retail",
            Owner = owner ?? _owner,
            CreationKey = key,
        };

    private static async Task<ChildTenantEntry> AddOwnedAsync(
        ParentToolHarness harness,
        string slug,
        ChildTenantStatus status = ChildTenantStatus.Ready,
        ChildTenantRuntimeState state = ChildTenantRuntimeState.Running)
    {
        var entry = await harness.AddChildAsync(slug, status, state);
        entry.Owner = _owner;
        entry.CreationKey = slug == "north" ? "key-1" : null;
        await harness.EntryStore.SaveAsync(entry);
        await harness.EntryStore.SaveChangesAsync();

        return entry;
    }
}
