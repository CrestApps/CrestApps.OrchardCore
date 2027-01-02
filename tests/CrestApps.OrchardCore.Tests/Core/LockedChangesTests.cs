using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Projects;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Locking.Distributed;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Core;

/// <summary>
/// The shared locked-change helper (recipe R11) on a real SQLite store: a read inside the lock returns what the database
/// holds, not the copy the session loaded before the lock; the change is committed before the lock is released, so
/// changes run at once all count; and a busy lock runs nothing.
/// </summary>
public sealed class LockedChangesTests
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task ReadFresh_ReturnsTheStoredRecord_NotTheSessionsStaleCopy()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync(services => services.RemoveAll<IDistributedLock>().AddSingleton<IDistributedLock, KeyedDistributedLock>());
        var project = await kit.AddProjectAsync();

        // Act: this unit of work loads the project, another renames it, then this one reads it plainly and fresh.
        var (plain, fresh) = await kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<Project>>();

            await manager.FindByIdAsync(project.ItemId);
            await kit.Harness.RunAsync(async others =>
            {
                var other = others.GetRequiredService<ICatalogManager<Project>>();
                var stored = await other.FindByIdAsync(project.ItemId);

                stored.Name = "Renamed";
                await other.UpdateAsync(stored);
            });

            var plain = (await manager.FindByIdAsync(project.ItemId)).Name;
            var changed = await services.GetRequiredService<ISession>().ChangeLockedAsync(
                services.GetRequiredService<IDistributedLock>(),
                ["project:" + project.ItemId],
                _timeout,
                null,
                async work => (await work.ReadFreshAsync(() => manager.FindByIdAsync(project.ItemId).AsTask(), ProjectsConstants.CollectionName)).Name,
                TestContext.Current.CancellationToken);

            return (plain, changed.Value);
        });

        // Assert: YesSql hands back the tracked copy; the helper reads the stored one.
        Assert.Equal("Migration", plain);
        Assert.Equal("Renamed", fresh);
    }

    [Fact]
    public async Task ChangesAtOnce_AreCommittedInsideTheLock_SoEveryOneCounts()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync(services => services.RemoveAll<IDistributedLock>().AddSingleton<IDistributedLock, KeyedDistributedLock>());
        var project = await kit.AddProjectAsync(project => project.BudgetThresholdPercent = 0);
        var everyoneChanged = new RaceWindow(10, TimeSpan.FromMilliseconds(200));

        // Act: ten units of work each add one to the project's threshold, under the project's lock, and keep their unit
        // of work open a moment after the change, as a request does.
        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => kit.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICatalogManager<Project>>();

            await manager.FindByIdAsync(project.ItemId);

            var changed = await services.GetRequiredService<ISession>().ChangeLockedAsync(
                services.GetRequiredService<IDistributedLock>(),
                ["project:" + project.ItemId],
                _timeout,
                null,
                async work =>
                {
                    var fresh = await work.ReadFreshAsync(() => manager.FindByIdAsync(project.ItemId).AsTask(), ProjectsConstants.CollectionName);

                    fresh.BudgetThresholdPercent++;
                    await manager.UpdateAsync(fresh);

                    return true;
                },
                TestContext.Current.CancellationToken);

            // The request goes on after the change, as the others make theirs.
            await everyoneChanged.ArriveAsync(TestContext.Current.CancellationToken);

            return changed.Locked;
        }), TestContext.Current.CancellationToken)));
        var stored = await kit.RunAsync(services => services.GetRequiredService<ICatalogManager<Project>>().FindByIdAsync(project.ItemId).AsTask());

        // Assert
        Assert.All(results, Assert.True);
        Assert.Equal(10, stored.BudgetThresholdPercent);
    }

    [Fact]
    public async Task BusyLock_RunsNothing()
    {
        // Arrange
        var locks = new KeyedDistributedLock();
        await using var kit = await ProjectsKit.CreateAsync(services => services.RemoveAll<IDistributedLock>().AddSingleton<IDistributedLock>(locks));
        var ran = false;

        await using var held = await locks.AcquireLockAsync("project:busy");

        // Act
        var result = await kit.RunAsync(services => services.GetRequiredService<ISession>().ChangeLockedAsync(
            locks,
            ["project:busy"],
            TimeSpan.FromMilliseconds(50),
            null,
            _ =>
            {
                ran = true;

                return Task.FromResult(true);
            },
            TestContext.Current.CancellationToken));

        // Assert
        Assert.False(result.Locked);
        Assert.False(ran);
    }
}
