using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.BackgroundTasks;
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
        var result = await Automation(services).EnsureCreatedAsync(Request(), _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        var first = await Automation(services).EnsureCreatedAsync(Request(firstKey, owner), _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var second = await Automation(services).EnsureCreatedAsync(Request(secondKey, owner), _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        await Automation(services).EnsureCreatedAsync(Request("key-1"), _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var other = await Automation(services).EnsureCreatedAsync(Request("key-2", new RecordRef("Contract", "c2")), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var nobody = await Automation(services).EnsureCreatedAsync(Request("key-3", default(RecordRef)), _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        var failed = await Automation(services).EnsureCreatedAsync(Request(), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var left = Assert.Single(await harness.EntryStore.ListAsync());
        var (leftStatus, leftError) = (left.Status, left.Error);
        harness.SetupError = null;
        var repeated = await Automation(services).EnsureCreatedAsync(Request(), _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        var result = await Automation(services).EnsureCreatedAsync(Request(), _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        var overLimit = await Automation(services).EnsureCreatedAsync(Request(), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var recipe = await Automation(services).EnsureCreatedAsync(blocked, _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        var result = await Automation(services).EnsureCreatedAsync(Request("key-1", new RecordRef("Contract", "gone")), _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        var suspended = await Automation(services).EnsureSuspendedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);
        var again = await Automation(services).EnsureSuspendedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);
        var resumed = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);
        var running = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        var refused = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget(null, _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var callsAfterRefusal = harness.BrokerCalls.Count;
        var all = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget(null, _owner, AllOfOwner: true), _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        var changes = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget(name, default), _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        var notOwned = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget("north", _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var displayName = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget("North tenant", default), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var noChildren = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget(null, _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var nothing = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget(null, default), _actor, cancellationToken: TestContext.Current.CancellationToken);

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
        var suspend = await Automation(services).EnsureSuspendedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);
        var resume = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(isSuspended, suspend.Succeeded);
        Assert.False(resume.Succeeded);
        Assert.Empty(harness.BrokerCalls);
    }

    [Fact]
    public async Task Resume_LeavesASuspensionAPersonMade_AndSaysWhoAndWhy()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north");
        await using var services = harness.Build();
        await services.GetRequiredService<ChildTenantManager>().SuspendAsync("entry-north", " Abuse report ");
        var target = new ChildTenantTarget(null, _owner);

        // Act
        var kept = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);
        var named = await Automation(services).EnsureResumedAsync(new ChildTenantTarget("north", default), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var asked = await Automation(services).EnsureResumedAsync(target, _actor, includeSuspendedByPerson: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.False(kept.Succeeded);
        Assert.False(kept.IsBusy);
        Assert.Contains("Abuse report", kept.GetError(), StringComparison.Ordinal);
        Assert.False(named.Succeeded);
        Assert.False(Assert.Single(named.Items).Suspension.IsByAutomation);
        Assert.True(asked.Succeeded, asked.GetError());
        Assert.Equal(["suspend:entry-north", "resume:entry-north"], harness.BrokerCalls);
        Assert.Null((await harness.EntryStore.FindByEntryIdAsync("entry-north")).Suspension);
        Assert.Equal("Abuse report", harness.AuditEvents.First(item => item.Name == HierarchyAuditEventNames.Suspended).AuditTrailEventItem.Details);
    }

    [Fact]
    public async Task Resume_LeavesASuspensionAPersonHolds()
    {
        // Arrange: the workflow suspends, then a person keeps the child tenant suspended.
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north");
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();
        var target = new ChildTenantTarget(null, _owner);
        var runningHold = await manager.HoldSuspensionAsync("entry-north", "Too early");
        var suspended = await Automation(services).EnsureSuspendedAsync(target, _actor, "Invoice 12 is overdue", cancellationToken: TestContext.Current.CancellationToken);
        var hold = await manager.HoldSuspensionAsync("entry-north", "Under investigation");

        // Act
        var paid = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);
        var byPerson = await manager.ResumeAsync("entry-north");

        // Assert
        Assert.False(runningHold.Succeeded);
        Assert.True(hold.Succeeded, hold.Error);
        Assert.Equal("Invoice 12 is overdue", Assert.Single(suspended.Items).Suspension.Reason);
        Assert.False(paid.Succeeded);
        Assert.Contains("Under investigation", paid.GetError(), StringComparison.Ordinal);
        Assert.True(byPerson.Succeeded, byPerson.Error);
        Assert.Contains(harness.AuditEvents, item => item.Name == HierarchyAuditEventNames.SuspensionHeld);
        Assert.Equal(["suspend:entry-north", "resume:entry-north"], harness.BrokerCalls);
    }

    [Fact]
    public async Task Resume_LeavesASuspensionNobodyRecorded()
    {
        // Arrange: it was suspended before suspensions were recorded.
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north", state: ChildTenantRuntimeState.Suspended);
        await using var services = harness.Build();

        // Act
        var changes = await Automation(services).EnsureResumedAsync(new ChildTenantTarget(null, _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.False(changes.Succeeded);
        Assert.Empty(harness.BrokerCalls);
    }

    [Theory]
    [InlineData(ChildTenantStatus.Failed, ChildTenantRuntimeState.Uninitialized)]
    [InlineData(ChildTenantStatus.PendingRemoval, ChildTenantRuntimeState.Suspended)]
    [InlineData(ChildTenantStatus.Removing, ChildTenantRuntimeState.Suspended)]
    [InlineData(ChildTenantStatus.Ready, ChildTenantRuntimeState.ChangedByPlatform)]
    public async Task ALeftover_DoesNotBlockTheOnlyChildThatIsInUse(ChildTenantStatus status, ChildTenantRuntimeState state)
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north");
        await AddOwnedAsync(harness, "south", status, state);
        await using var services = harness.Build();
        var target = new ChildTenantTarget(null, _owner);

        // Act
        var suspended = await Automation(services).EnsureSuspendedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);
        var resumed = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.All([suspended, resumed], changes =>
        {
            Assert.True(changes.Succeeded, changes.GetError());
            Assert.Equal("entry-north", Assert.Single(changes.Items).Entry.EntryId);

            var skipped = Assert.Single(changes.Skipped);
            Assert.Equal("entry-south", skipped.Entry.EntryId);
            Assert.False(string.IsNullOrEmpty(skipped.Result.Error));
        });
        Assert.Equal(["suspend:entry-north", "resume:entry-north"], harness.BrokerCalls);
    }

    [Fact]
    public async Task Suspend_WhileAnotherRunHoldsTheChild_IsBusy_AfterWaitingAsLongAsASetup()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north");
        harness.HeldLocks.Add("TenantHierarchy:Child:entry-north");
        await using var services = harness.Build();

        // Act
        var byAutomation = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget(null, _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var automationWait = harness.LockWaits["TenantHierarchy:Child:entry-north"];
        var byPerson = await services.GetRequiredService<ChildTenantManager>().SuspendAsync("entry-north");
        var personWait = harness.LockWaits["TenantHierarchy:Child:entry-north"];

        // Assert
        Assert.True(byAutomation.IsBusy);
        Assert.False(byAutomation.Succeeded);
        Assert.True(byPerson.IsBusy);
        Assert.True(automationWait >= TimeSpan.FromMinutes(1));
        Assert.True(personWait <= TimeSpan.FromSeconds(10));
        Assert.Empty(harness.BrokerCalls);
    }

    [Fact]
    public async Task Suspend_OfAChildThatIsBeingSetUp_IsBusy()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north", ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Initializing);
        await using var services = harness.Build();

        // Act
        var byOwner = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget(null, _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var byName = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget("north", default), _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(byOwner.IsBusy);
        Assert.True(byName.IsBusy);
        Assert.Empty(harness.BrokerCalls);
    }

    [Fact]
    public async Task EveryChangeOfAChild_WaitsForItsLock()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north");
        harness.HeldLocks.Add("TenantHierarchy:Child:entry-north");
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();

        // Act
        TenantHierarchyResult[] results =
        [
            await manager.SuspendAsync("entry-north"),
            await manager.ResumeAsync("entry-north"),
            await manager.HoldSuspensionAsync("entry-north"),
            await manager.ReloadAsync("entry-north"),
            await manager.RemoveAsync("entry-north"),
            await manager.RestoreAsync("entry-north"),
            await manager.DiscardAsync("entry-north"),
            await manager.DismissAsync("entry-north"),
            (await manager.RetryAsync("entry-north")).Result,
            await manager.SetFeaturesAsync("entry-north", ["OrchardCore.Forms"], true),
            await manager.SetOwnerAsync("entry-north", _owner),
            (await manager.UpdateAsync("entry-north", "North", "north", null)).Result,
        ];

        // Assert
        Assert.All(results, result => Assert.True(result.IsBusy, result.Error));
        Assert.Empty(harness.BrokerCalls);
    }

    [Fact]
    public async Task ANewAddress_WaitsForARunningCreation_AndANewNameDoesNot()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north");
        harness.HeldLocks.Add($"TenantHierarchy:Create:{harness.Settings.TenantId}");
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();

        // Act
        var (address, _) = await manager.UpdateAsync("entry-north", "North", "north-new", null);
        var (name, _) = await manager.UpdateAsync("entry-north", "Northern", "north", null);
        harness.HeldLocks.Clear();
        var (later, _) = await manager.UpdateAsync("entry-north", "Northern", "north-new", null);

        // Assert
        Assert.True(address.IsBusy);
        Assert.True(name.Succeeded, name.Error);
        Assert.True(later.Succeeded, later.Error);
    }

    [Fact]
    public async Task AChildThatIsBeingRemoved_CannotBeResumed_AndItsRemovalContinues()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync(policy => policy.RemovalGraceDays = 7);
        await harness.AddChildAsync("north", ChildTenantStatus.Removing, ChildTenantRuntimeState.Suspended);
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();

        // Act
        var resumed = await manager.ResumeAsync("entry-north");
        var callsAfterResume = harness.BrokerCalls.Count;
        var removed = await manager.RemoveAsync("entry-north");

        // Assert
        Assert.False(resumed.Succeeded);
        Assert.Equal(0, callsAfterResume);
        Assert.True(removed.Succeeded, removed.Error);
        Assert.Equal(["remove:entry-north"], harness.BrokerCalls);
        Assert.Empty(await harness.EntryStore.ListAsync());
    }

    [Fact]
    public async Task RemoveDue_LeavesAChildThatIsLocked()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddDueAsync(harness, "north");
        await AddDueAsync(harness, "south");
        harness.HeldLocks.Add("TenantHierarchy:Child:entry-south");
        await using var services = harness.Build();

        // Act
        var count = await services.GetRequiredService<ChildTenantManager>().RemoveDueAsync();

        // Assert
        Assert.Equal(1, count);
        Assert.Equal(["remove:entry-north"], harness.BrokerCalls);
        Assert.Equal("entry-south", Assert.Single(await harness.EntryStore.ListAsync()).EntryId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Create_InterruptedBeforeTheEntryKnewItsTenant_ContinuesOrStartsAgain(bool isTenantWritten)
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        var entry = await AddOwnedAsync(harness, "north", ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Uninitialized);
        entry.TenantId = null;
        await harness.EntryStore.SaveAsync(entry);
        await harness.EntryStore.SaveChangesAsync();

        if (isTenantWritten)
        {
            harness.WrittenTenants.Add(entry.EntryId);
        }

        await using var services = harness.Build();

        // Act
        var result = await Automation(services).EnsureCreatedAsync(Request(), _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var left = Assert.Single(await harness.EntryStore.ListAsync());
        string[] expectedCalls = isTenantWritten
            ? [$"setup:{entry.EntryId}"]
            : [$"remove:{entry.EntryId}", $"create:{left.EntryId}", $"setup:{left.EntryId}"];

        Assert.True(result.Result.Succeeded, result.Result.Error);
        Assert.Equal(!isTenantWritten, result.Created);
        Assert.Equal(ChildTenantStatus.Ready, left.Status);
        Assert.Equal(expectedCalls, harness.BrokerCalls);
    }

    [Fact]
    public async Task Maintenance_EndsWhatWasInterrupted()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("running", ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Running);
        await harness.AddChildAsync("never-ran", ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Uninitialized);
        await harness.AddChildAsync("starting", ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Initializing);
        await harness.AddChildAsync("removing", ChildTenantStatus.Removing, ChildTenantRuntimeState.Suspended);
        await harness.AddChildAsync("locked", ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Uninitialized);
        var recent = await harness.AddChildAsync("recent", ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Uninitialized);
        recent.CreatedUtc = new DateTime(2026, 11, 18, 11, 55, 0, DateTimeKind.Utc);
        await harness.EntryStore.SaveAsync(recent);
        await harness.EntryStore.SaveChangesAsync();
        harness.HeldLocks.Add("TenantHierarchy:Child:entry-locked");
        await using var services = harness.Build();

        // Act
        var count = await services.GetRequiredService<ChildTenantManager>().ContinueInterruptedAsync();

        // Assert
        var entries = (await harness.EntryStore.ListAsync()).ToDictionary(entry => entry.EntryId, StringComparer.Ordinal);

        Assert.Equal(3, count);
        Assert.Equal(ChildTenantStatus.Ready, entries["entry-running"].Status);
        Assert.Equal(ChildTenantStatus.Failed, entries["entry-never-ran"].Status);
        Assert.False(string.IsNullOrEmpty(entries["entry-never-ran"].Error));
        Assert.DoesNotContain("entry-removing", entries.Keys);
        Assert.All(["entry-starting", "entry-locked", "entry-recent"], id => Assert.Equal(ChildTenantStatus.Provisioning, entries[id].Status));
        Assert.Equal(["remove:entry-removing", "setup:entry-running"], harness.BrokerCalls.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Retry_ThatIsNotAllowed_KeepsTheFailedChild(bool isCreationBusy)
    {
        // Arrange: another creation runs, or the policy no longer allows the recipe.
        await using var harness = await ParentToolHarness.CreateAsync(policy => policy.Recipes = isCreationBusy ? ["Retail"] : ["Blog"]);
        await AddOwnedAsync(harness, "north", ChildTenantStatus.Failed, ChildTenantRuntimeState.Uninitialized);

        if (isCreationBusy)
        {
            harness.HeldLocks.Add($"TenantHierarchy:Create:{harness.Settings.TenantId}");
        }

        await using var services = harness.Build();

        // Act
        var (result, _) = await services.GetRequiredService<ChildTenantManager>().RetryAsync("entry-north");

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal(isCreationBusy, result.IsBusy);
        Assert.Empty(harness.BrokerCalls);
        Assert.Equal(ChildTenantStatus.Failed, Assert.Single(await harness.EntryStore.ListAsync()).Status);
    }

    [Fact]
    public async Task Retry_AtTheLimit_ReplacesTheFailedChild_AndAFailureLeavesOneToRetry()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync(policy => policy.MaxChildren = 1);
        await AddOwnedAsync(harness, "north", ChildTenantStatus.Failed, ChildTenantRuntimeState.Uninitialized);
        harness.CreateError = "The settings could not be written.";
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();

        // Act
        var (failed, _) = await manager.RetryAsync("entry-north");
        var left = Assert.Single(await harness.EntryStore.ListAsync());
        var (leftId, leftStatus, leftError) = (left.EntryId, left.Status, left.Error);
        harness.CreateError = null;
        var (repeated, entry) = await manager.RetryAsync(leftId);

        // Assert
        Assert.False(failed.Succeeded);
        Assert.Equal(ChildTenantStatus.Failed, leftStatus);
        Assert.Equal("The settings could not be written.", leftError);
        Assert.True(repeated.Succeeded, repeated.Error);
        Assert.Equal(_owner, entry.Owner);
        Assert.Equal("key-1", entry.CreationKey);
    }

    [Fact]
    public async Task AnOwner_IsFoundHoweverItsKindIsSpelled()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        harness.RecordSources.Add(new TestRecordSource("Contract", ("c1", "Contract 1"), ("C1", "Another contract")));
        await using var services = harness.Build();
        var lower = new RecordRef("contract", "c1");

        // Act
        var created = await Automation(services).EnsureCreatedAsync(Request("key-1", lower), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var repeated = await Automation(services).EnsureCreatedAsync(Request("key-2", _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var suspended = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget("north", new RecordRef("CONTRACT", "c1")), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var otherId = await Automation(services).EnsureResumedAsync(new ChildTenantTarget(null, new RecordRef("Contract", "C1")), _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(created.Result.Succeeded, created.Result.Error);
        Assert.Equal(_owner, created.Entry.Owner);
        Assert.False(repeated.Created);
        Assert.True(suspended.Succeeded, suspended.GetError());
        Assert.False(otherId.Succeeded);
        Assert.Single(await harness.EntryStore.ListByOwnerAsync(lower));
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

    [Theory]
    [InlineData(ChildTenantStatus.Provisioning, ChildTenantRuntimeState.Suspended)]
    [InlineData(ChildTenantStatus.Failed, ChildTenantRuntimeState.Running)]
    [InlineData(ChildTenantStatus.Failed, ChildTenantRuntimeState.Suspended)]
    public async Task ASiteThatExists_IsNotRemovedByARetry_ADiscardOrARepeatedRequest(ChildTenantStatus status, ChildTenantRuntimeState state)
    {
        // Arrange: the maintenance runs first, which once marked a suspended site as a setup that failed.
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north", status, state);
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();
        await manager.ContinueInterruptedAsync();

        // Act
        var (retried, _) = await manager.RetryAsync("entry-north");
        var discarded = await manager.DiscardAsync("entry-north");
        var requested = await Automation(services).EnsureCreatedAsync(Request(), _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var isInterrupted = status == ChildTenantStatus.Provisioning;
        var left = Assert.Single(await harness.EntryStore.ListAsync());

        Assert.False(retried.Succeeded);
        Assert.False(discarded.Succeeded);
        Assert.Equal(isInterrupted, requested.Result.Succeeded);
        Assert.False(requested.Created);
        Assert.Equal("entry-north", left.EntryId);
        Assert.Equal(isInterrupted ? ChildTenantStatus.Ready : ChildTenantStatus.Failed, left.Status);
        Assert.Equal(state, harness.States["entry-north"]);
        Assert.DoesNotContain(harness.BrokerCalls, call => call.StartsWith("remove:", StringComparison.Ordinal) || call.StartsWith("create:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Maintenance_FinishesTheSetupOfASuspendedSite_AndKeepsWhoSuspendedIt()
    {
        // Arrange: the workflow suspended a site whose setup is not recorded as finished.
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north");
        await using var services = harness.Build();
        var target = new ChildTenantTarget(null, _owner);
        await Automation(services).EnsureSuspendedAsync(target, _actor, "Invoice 12 is overdue", cancellationToken: TestContext.Current.CancellationToken);
        var entry = await harness.EntryStore.FindByEntryIdAsync("entry-north");
        entry.Status = ChildTenantStatus.Provisioning;
        await harness.EntryStore.SaveAsync(entry);
        await harness.EntryStore.SaveChangesAsync();

        // Act
        await services.GetRequiredService<ChildTenantManager>().ContinueInterruptedAsync();
        entry = await harness.EntryStore.FindByEntryIdAsync("entry-north");
        var (status, reason) = (entry.Status, entry.Suspension?.Reason);
        var paid = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(ChildTenantStatus.Ready, status);
        Assert.Equal("Invoice 12 is overdue", reason);
        Assert.True(paid.Succeeded, paid.GetError());
    }

    [Fact]
    public async Task ARunningSiteWhoseSetupWasNotFinished_CanBeSuspended()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north", ChildTenantStatus.Provisioning);
        await AddOwnedAsync(harness, "south", ChildTenantStatus.Provisioning);
        await using var services = harness.Build();

        // Act
        var byWorkflow = await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget("north", default), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var byPerson = await services.GetRequiredService<ChildTenantManager>().SuspendAsync("entry-south");

        // Assert
        Assert.True(byWorkflow.Succeeded, byWorkflow.GetError());
        Assert.True(byPerson.Succeeded, byPerson.Error);
        Assert.All(await harness.EntryStore.ListAsync(), entry =>
        {
            Assert.Equal(ChildTenantStatus.Ready, entry.Status);
            Assert.Equal(entry.EntryId == "entry-north", entry.Suspension.IsByAutomation);
            Assert.Equal(ChildTenantRuntimeState.Suspended, harness.States[entry.EntryId]);
        });
    }

    [Fact]
    public async Task ASetupThatCannotBeFinished_EndsWithItsReason_NotAsBusy()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north", ChildTenantStatus.Provisioning);
        harness.SetupError = "Its setup account could not be turned off.";
        await using var services = harness.Build();

        // Act
        var resumed = await Automation(services).EnsureResumedAsync(new ChildTenantTarget(null, _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var reloaded = await services.GetRequiredService<ChildTenantManager>().ReloadAsync("entry-north");

        // Assert
        Assert.False(resumed.Succeeded);
        Assert.False(resumed.IsBusy);
        Assert.Contains("could not be turned off", resumed.GetError(), StringComparison.Ordinal);
        Assert.False(reloaded.IsBusy);
    }

    [Fact]
    public async Task Create_WhoseFirstStartIsSlow_IsBusy_AndARepeatFinishesIt()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        harness.IsSetupSlow = true;
        await using var services = harness.Build();

        // Act
        var slow = await Automation(services).EnsureCreatedAsync(Request(), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var eventsOfSlow = harness.AuditEvents.Select(item => item.Name).ToList();
        harness.IsSetupSlow = false;
        var repeated = await Automation(services).EnsureCreatedAsync(Request(), _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(slow.Result.IsBusy, slow.Result.Error);
        Assert.Equal([HierarchyAuditEventNames.Created], eventsOfSlow);
        Assert.True(repeated.Result.Succeeded, repeated.Result.Error);
        Assert.False(repeated.Created);
        Assert.Equal(slow.Entry.EntryId, Assert.Single(await harness.EntryStore.ListAsync()).EntryId);
    }

    [Fact]
    public async Task Resume_LeavesASiteThePlatformSuspendedAgain()
    {
        // Arrange: the workflow suspends it, then a platform administrator turns it on and off again.
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north");
        await using var services = harness.Build();
        var target = new ChildTenantTarget(null, _owner);
        await Automation(services).EnsureSuspendedAsync(target, _actor, "Invoice 12 is overdue", cancellationToken: TestContext.Current.CancellationToken);
        harness.SetState("entry-north", ChildTenantRuntimeState.Running);
        harness.SetState("entry-north", ChildTenantRuntimeState.Suspended);

        // Act
        var paid = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.False(paid.Succeeded);
        Assert.False(paid.IsBusy);
        Assert.DoesNotContain("Invoice 12", paid.GetError(), StringComparison.Ordinal);
        Assert.Equal(ChildTenantRuntimeState.Suspended, harness.States["entry-north"]);
    }

    [Fact]
    public async Task ASuspensionThatThrows_LeavesNoRecordForALaterOne()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north");
        harness.ThrowingSuspensions.Add("entry-north");
        await using var services = harness.Build();
        var target = new ChildTenantTarget(null, _owner);

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => Automation(services).EnsureSuspendedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken));
        var suspension = (await harness.EntryStore.FindByEntryIdAsync("entry-north")).Suspension;
        harness.SetState("entry-north", ChildTenantRuntimeState.Suspended);
        var paid = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(suspension);
        Assert.False(paid.Succeeded);
    }

    [Fact]
    public async Task AChildSeenRunning_LosesTheRecordOfAnEarlierSuspension()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north");
        await using var services = harness.Build();
        await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget(null, _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);
        harness.SetState("entry-north", ChildTenantRuntimeState.Running);

        // Act
        await services.GetRequiredService<ChildTenantManager>().ReloadAsync("entry-north");

        // Assert
        Assert.Null((await harness.EntryStore.FindByEntryIdAsync("entry-north")).Suspension);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Suspend_OfAChildThatIsBeingRemovedAndStillOnline_Fails(bool byName)
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north", ChildTenantStatus.Removing);
        await AddOwnedAsync(harness, "south");
        await using var services = harness.Build();

        // Act
        var changes = await Automation(services).EnsureSuspendedAsync(byName ? new ChildTenantTarget("north", default) : new ChildTenantTarget(null, _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert: the one that is in use is suspended, and the task does not say that everything is offline.
        string[] expectedCalls = byName ? [] : ["suspend:entry-south"];

        Assert.False(changes.Succeeded);
        Assert.Contains("is being removed", changes.GetError(), StringComparison.Ordinal);
        Assert.Equal(expectedCalls, harness.BrokerCalls);
    }

    [Fact]
    public async Task Maintenance_WithOneChildThatThrows_HandlesTheOthers()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddDueAsync(harness, "east");
        await AddDueAsync(harness, "south");
        await harness.AddChildAsync("removing", ChildTenantStatus.Removing, ChildTenantRuntimeState.Suspended);
        await harness.AddChildAsync("halfway", ChildTenantStatus.Provisioning);
        harness.ThrowingRemovals.Add("entry-east");
        harness.ThrowingRemovals.Add("entry-removing");
        await using var services = harness.Build();

        // Act
        await new ChildTenantMaintenanceBackgroundTask().DoWorkAsync(services, TestContext.Current.CancellationToken);

        // Assert: those that threw are tried again by the next run.
        var entries = (await harness.EntryStore.ListAsync()).ToDictionary(entry => entry.EntryId, entry => entry.Status, StringComparer.Ordinal);

        Assert.Equal(3, entries.Count);
        Assert.Equal(ChildTenantStatus.Removing, entries["entry-east"]);
        Assert.Equal(ChildTenantStatus.Removing, entries["entry-removing"]);
        Assert.Equal(ChildTenantStatus.Ready, entries["entry-halfway"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARemovalAPersonCanceled_KeepsTheChildSuspendedForThem(bool isScheduledByPerson)
    {
        // Arrange: a workflow suspends the child tenant. A removal that was scheduled before removals held it is restored too.
        await using var harness = await ParentToolHarness.CreateAsync(policy => policy.RemovalGraceDays = 7);
        await AddOwnedAsync(harness, "north");
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();
        var target = new ChildTenantTarget(null, _owner);
        await Automation(services).EnsureSuspendedAsync(target, _actor, "Invoice 12 is overdue", cancellationToken: TestContext.Current.CancellationToken);

        if (isScheduledByPerson)
        {
            await manager.RemoveAsync("entry-north");
            Assert.False((await harness.EntryStore.FindByEntryIdAsync("entry-north")).Suspension.CanBeLiftedByAutomation);
        }
        else
        {
            var entry = await harness.EntryStore.FindByEntryIdAsync("entry-north");
            entry.Status = ChildTenantStatus.PendingRemoval;
            await harness.EntryStore.SaveAsync(entry);
            await harness.EntryStore.SaveChangesAsync();
        }

        // Act
        var restored = await manager.RestoreAsync("entry-north");
        var paid = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);
        var byPerson = await manager.ResumeAsync("entry-north");

        // Assert
        Assert.True(restored.Succeeded, restored.Error);
        Assert.False(paid.Succeeded);
        Assert.False(paid.IsBusy);
        Assert.True(byPerson.Succeeded, byPerson.Error);
    }

    [Fact]
    public async Task ARemovalAPersonStarted_ThatFails_KeepsTheChildSuspendedForThem()
    {
        // Arrange: the policy has no grace period, so the removal starts at once.
        await using var harness = await ParentToolHarness.CreateAsync(policy => policy.RemovalGraceDays = 0);
        await AddOwnedAsync(harness, "north");
        harness.RemovalError = "The database could not be removed.";
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();
        var target = new ChildTenantTarget(null, _owner);
        await Automation(services).EnsureSuspendedAsync(target, _actor, "Invoice 12 is overdue", cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var removed = await manager.RemoveAsync("entry-north");
        var paid = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);
        var stateAfterPayment = harness.States["entry-north"];
        var byPerson = await manager.ResumeAsync("entry-north");

        // Assert
        Assert.False(removed.Succeeded);
        Assert.False(paid.Succeeded);
        Assert.Equal(ChildTenantRuntimeState.Suspended, stateAfterPayment);
        Assert.True(byPerson.Succeeded, byPerson.Error);
    }

    [Theory]
    [InlineData(ChildTenantStatus.Ready, ChildTenantStatus.Ready)]
    [InlineData(ChildTenantStatus.Failed, ChildTenantStatus.Ready)]
    [InlineData(ChildTenantStatus.PendingRemoval, ChildTenantStatus.PendingRemoval)]
    public async Task Maintenance_TurnsOffTheSetupAccountOfASiteThatRuns(ChildTenantStatus status, ChildTenantStatus expected)
    {
        // Arrange: the suspended one runs no code, so its account waits until it runs.
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north", status);
        await harness.AddChildAsync("south", ChildTenantStatus.Ready, ChildTenantRuntimeState.Suspended);
        await harness.ChangeInAnotherRequestAsync("entry-north", entry => entry.IsSetupAccountOpen = true);
        await harness.ChangeInAnotherRequestAsync("entry-south", entry => entry.IsSetupAccountOpen = true);
        await using var services = harness.Build();

        // Act
        await services.GetRequiredService<ChildTenantManager>().ContinueInterruptedAsync();

        // Assert
        var entries = (await harness.EntryStore.ListAsync()).ToDictionary(entry => entry.EntryId, StringComparer.Ordinal);

        Assert.Equal(["setup:entry-north"], harness.BrokerCalls);
        Assert.False(entries["entry-north"].IsSetupAccountOpen);
        Assert.Equal(expected, entries["entry-north"].Status);
        Assert.True(entries["entry-south"].IsSetupAccountOpen);
    }

    [Fact]
    public async Task Maintenance_ThatCannotFinishAFailedChild_RecordsNoSecondFailure()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north", ChildTenantStatus.Failed);
        await harness.ChangeInAnotherRequestAsync("entry-north", entry => entry.IsSetupAccountOpen = true);
        harness.SetupError = "Its setup account could not be turned off.";
        await using var services = harness.Build();

        // Act
        await services.GetRequiredService<ChildTenantManager>().ContinueInterruptedAsync();

        // Assert
        Assert.Equal(["setup:entry-north"], harness.BrokerCalls);
        Assert.Empty(harness.AuditEvents);
    }

    [Fact]
    public async Task KeepSuspensions_WaitsForTheChild_AndKeepsWhatAnotherRequestSaved()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north");
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();
        await Automation(services).EnsureSuspendedAsync(new ChildTenantTarget(null, _owner), _actor, cancellationToken: TestContext.Current.CancellationToken);
        var entry = await harness.EntryStore.FindByEntryIdAsync("entry-north");
        var versions = new Dictionary<string, (string Previous, string Current)>(StringComparer.Ordinal)
        {
            [entry.TenantId] = (harness.Versions["entry-north"], "after-policy"),
        };
        await harness.ChangeInAnotherRequestAsync("entry-north", stored => stored.DisplayName = "Renamed");

        // Act
        harness.HeldLocks.Add("TenantHierarchy:Child:entry-north");
        var whileLocked = await manager.KeepSuspensionsAsync(versions);
        harness.HeldLocks.Clear();
        var afterwards = await manager.KeepSuspensionsAsync(versions);

        // Assert
        entry = await harness.EntryStore.ReloadAsync("entry-north");

        Assert.Equal(0, whileLocked);
        Assert.Equal(1, afterwards);
        Assert.Equal("Renamed", entry.DisplayName);
        Assert.Equal("after-policy", entry.Suspension.SettingsVersionId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task APersonWhoActsWhileAPolicyIsSaved_KeepsTheChildSuspended(bool isRemovalCanceled)
    {
        // Arrange: the policy wrote the settings again, and the suspension does not name their new version yet.
        await using var harness = await ParentToolHarness.CreateAsync(policy => policy.RemovalGraceDays = 7);
        await AddOwnedAsync(harness, "north");
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();
        var target = new ChildTenantTarget(null, _owner);
        await Automation(services).EnsureSuspendedAsync(target, _actor, "Invoice 12 is overdue", cancellationToken: TestContext.Current.CancellationToken);
        var tenantId = (await harness.EntryStore.FindByEntryIdAsync("entry-north")).TenantId;
        var previous = harness.Versions["entry-north"];
        harness.Versions["entry-north"] = "after-policy";

        // Act
        var acted = isRemovalCanceled
            ? await manager.RemoveAsync("entry-north")
            : await manager.HoldSuspensionAsync("entry-north", "Under investigation");
        await manager.KeepSuspensionsAsync(new Dictionary<string, (string Previous, string Current)>(StringComparer.Ordinal) { [tenantId] = (previous, "after-policy") });

        if (isRemovalCanceled)
        {
            // The entry of a removal is restored without the manager, whose own hold would hide a missing one.
            await harness.ChangeInAnotherRequestAsync("entry-north", entry => entry.Status = ChildTenantStatus.Ready);
        }

        var paid = await Automation(services).EnsureResumedAsync(target, _actor, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(acted.Succeeded, acted.Error);
        Assert.False(paid.Succeeded);
        Assert.Equal(ChildTenantRuntimeState.Suspended, harness.States["entry-north"]);

        if (!isRemovalCanceled)
        {
            Assert.Equal("Under investigation", Assert.Single(harness.AuditEvents, item => item.Name == HierarchyAuditEventNames.SuspensionHeld).AuditTrailEventItem.Details);
        }
    }

    [Fact]
    public async Task Maintenance_ThatCannotTurnOffTheAccountOfAChildBeingRemoved_EndsTheRemoval()
    {
        // Arrange: the platform turned the site on after its removal was interrupted.
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north", ChildTenantStatus.Removing);
        await harness.ChangeInAnotherRequestAsync("entry-north", entry => entry.IsSetupAccountOpen = true);
        harness.SetupError = "Its setup account could not be turned off.";
        await using var services = harness.Build();
        var manager = services.GetRequiredService<ChildTenantManager>();

        // Act
        await manager.ContinueInterruptedAsync();
        var entry = await harness.EntryStore.FindByEntryIdAsync("entry-north");
        var (status, isOpen) = (entry.Status, entry.IsSetupAccountOpen);
        var suspended = await manager.SuspendAsync("entry-north");

        // Assert: a person can act on it again, and its account is not forgotten.
        Assert.Equal(ChildTenantStatus.Ready, status);
        Assert.True(isOpen);
        Assert.Single(harness.AuditEvents, item => item.Name == HierarchyAuditEventNames.RemovalFailed);
        Assert.True(suspended.Succeeded, suspended.Error);
        Assert.DoesNotContain("remove:entry-north", harness.BrokerCalls);
    }

    [Fact]
    public async Task Retry_WhoseHostAnotherTenantTook_IsRefused()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        var failed = await AddOwnedAsync(harness, "north", ChildTenantStatus.Failed, ChildTenantRuntimeState.Uninitialized);
        harness.TakenHosts.Add(failed.Host);
        await using var services = harness.Build();

        // Act
        var (result, _) = await services.GetRequiredService<ChildTenantManager>().RetryAsync("entry-north");

        // Assert
        Assert.False(result.Succeeded);
        Assert.Empty(harness.BrokerCalls);
        Assert.Equal("entry-north", Assert.Single(await harness.EntryStore.ListAsync()).EntryId);
    }

    private static IChildTenantProvisioner Automation(IServiceProvider services)
        => services.GetRequiredService<IChildTenantProvisioner>();

    private static CreateChildTenantRequest Request(string key = "key-1", RecordRef? owner = null)
        => new()
        {
            DisplayName = "North",
            Slug = "north",
            RecipeName = "Retail",
            Owner = owner ?? _owner,
            CreationKey = key,
        };

    private static async Task AddDueAsync(ParentToolHarness harness, string slug)
    {
        var entry = await harness.AddChildAsync(slug, ChildTenantStatus.PendingRemoval, ChildTenantRuntimeState.Suspended);
        entry.RetainUntilUtc = new DateTime(2026, 11, 18, 11, 0, 0, DateTimeKind.Utc);
        await harness.EntryStore.SaveAsync(entry);
        await harness.EntryStore.SaveChangesAsync();
    }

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
