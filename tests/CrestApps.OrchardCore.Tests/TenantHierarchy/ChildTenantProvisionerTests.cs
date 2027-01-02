using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.Tests.TenantHierarchy.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// What another module, such as one that sells sites, can ask of a parent tenant, and what it hears back.
/// </summary>
public sealed class ChildTenantProvisionerTests
{
    private static readonly HierarchyActor _actor = new(null, "Subscription: s1");
    private static readonly RecordRef _owner = new("Subscription", "s1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Check_TellsWhatIsWrong_AndTheAddress()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north");
        await using var services = harness.Build();

        // Act
        var free = await Provisioner(services).CheckAsync(Request("south"), Token);
        var taken = await Provisioner(services).CheckAsync(Request("north"), Token);
        var reserved = await Provisioner(services).CheckAsync(Request("admin"), Token);

        // Assert
        Assert.True(free.IsValid, string.Join(' ', free.Errors.Values));
        Assert.Equal("https://south.firm.platform.com", free.Address);
        Assert.Equal([nameof(CreateChildTenantRequest.Slug)], taken.Errors.Keys);
        Assert.Equal([nameof(CreateChildTenantRequest.Slug)], reserved.Errors.Keys);
        Assert.Null(reserved.Address);
        Assert.Single(await harness.EntryStore.ListAsync());
    }

    [Fact]
    public async Task FindByOwner_ReturnsItsChildren_WithTheirState()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("other");
        await AddOwnedAsync(harness, "north", ChildTenantRuntimeState.Suspended);
        await using var services = harness.Build();

        // Act
        var found = await Provisioner(services).FindByOwnerAsync(_owner, Token);

        // Assert
        var info = Assert.Single(found);
        Assert.Equal("north", info.Entry.Slug);
        Assert.Equal(ChildTenantRuntimeState.Suspended, info.State);
        Assert.Empty(await Provisioner(services).FindByOwnerAsync(default, Token));
    }

    [Theory]
    [InlineData(ChildTenantRuntimeState.Running)]
    [InlineData(ChildTenantRuntimeState.Suspended)]
    public async Task Remove_SuspendsFirst_AndCanBeRepeated(ChildTenantRuntimeState state)
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north", state);
        await using var services = harness.Build();
        var target = new ChildTenantTarget(null, _owner);

        // Act
        var first = await Provisioner(services).EnsureRemovedAsync(target, _actor, "The subscription ended", Token);
        var second = await Provisioner(services).EnsureRemovedAsync(target, _actor, cancellationToken: Token);

        // Assert
        Assert.True(first.Succeeded, first.GetError());
        Assert.True(Assert.Single(first.Items).Changed);
        Assert.Empty(await harness.EntryStore.ListAsync());
        Assert.Contains("remove:entry-north", harness.BrokerCalls);
        Assert.Equal(state == ChildTenantRuntimeState.Running, harness.BrokerCalls.Contains("suspend:entry-north"));
        Assert.True(second.Succeeded, second.GetError());
        Assert.Empty(second.Items);
    }

    [Fact]
    public async Task Remove_WithAGracePeriod_SchedulesItOnce()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync(policy => policy.RemovalGraceDays = 30);
        await AddOwnedAsync(harness, "north", ChildTenantRuntimeState.Running);
        await using var services = harness.Build();
        var target = new ChildTenantTarget("north", _owner);

        // Act
        var first = await Provisioner(services).EnsureRemovedAsync(target, _actor, cancellationToken: Token);
        var until = (await harness.EntryStore.FindByEntryIdAsync("entry-north")).RetainUntilUtc;
        var second = await Provisioner(services).EnsureRemovedAsync(target, _actor, cancellationToken: Token);

        // Assert
        var entry = await harness.EntryStore.FindByEntryIdAsync("entry-north");

        Assert.True(Assert.Single(first.Items).Changed);
        Assert.False(Assert.Single(second.Items).Changed);
        Assert.Equal(ChildTenantStatus.PendingRemoval, entry.Status);
        Assert.NotNull(until);
        Assert.Equal(until, entry.RetainUntilUtc);
        Assert.DoesNotContain("remove:entry-north", harness.BrokerCalls);
        Assert.Single(harness.AuditEvents, item => item.Name == HierarchyAuditEventNames.RemovalScheduled);
    }

    [Fact]
    public async Task Remove_OfSomeoneElsesChild_IsRefused()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await AddOwnedAsync(harness, "north", ChildTenantRuntimeState.Suspended);
        await using var services = harness.Build();

        // Act
        var changes = await Provisioner(services).EnsureRemovedAsync(new ChildTenantTarget("north", new RecordRef("Subscription", "s2")), _actor, cancellationToken: Token);

        // Assert
        Assert.False(changes.Succeeded);
        Assert.Single(await harness.EntryStore.ListAsync());
    }

    [Fact]
    public async Task Observers_HearWhatHappens_AndAFailingOneChangesNothing()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        var observer = new RecordingChildTenantObserver();
        harness.Observers.Add(new ThrowingChildTenantObserver());
        harness.Observers.Add(observer);
        await using var services = harness.Build();
        var provisioner = Provisioner(services);
        var target = new ChildTenantTarget("south", _owner);

        // Act
        harness.SetupError = "The recipe failed.";
        await provisioner.EnsureCreatedAsync(Request("south"), _actor, Token);
        harness.SetupError = null;
        var created = await provisioner.EnsureCreatedAsync(Request("south"), _actor, Token);
        await provisioner.EnsureCreatedAsync(Request("south"), _actor, Token);
        await provisioner.EnsureSuspendedAsync(target, _actor, "Late", Token);
        await provisioner.EnsureSuspendedAsync(target, _actor, "Late", Token);
        await provisioner.EnsureResumedAsync(target, _actor, cancellationToken: Token);
        var removed = await provisioner.EnsureRemovedAsync(target, _actor, cancellationToken: Token);

        // Assert: the failed setup is removed when it is created again, and a repeat says nothing.
        Assert.True(created.Result.Succeeded, created.Result.Error);
        Assert.True(removed.Succeeded, removed.GetError());
        Assert.Equal(["failed:south", "removed:south", "created:south", "suspended:south", "resumed:south", "suspended:south", "removed:south"], observer.Calls);
    }

    private static async Task AddOwnedAsync(ParentToolHarness harness, string slug, ChildTenantRuntimeState state)
    {
        var entry = await harness.AddChildAsync(slug, state: state);
        entry = await harness.EntryStore.FindByEntryIdAsync(entry.EntryId);
        entry.Owner = _owner;
        await harness.EntryStore.SaveAsync(entry);
        await harness.EntryStore.SaveChangesAsync();
    }

    private static CreateChildTenantRequest Request(string slug)
        => new()
        {
            DisplayName = "South",
            Slug = slug,
            RecipeName = "Retail",
            Owner = _owner,
            CreationKey = "checkout:1",
        };

    private static IChildTenantProvisioner Provisioner(IServiceProvider services)
        => services.GetRequiredService<IChildTenantProvisioner>();
}
