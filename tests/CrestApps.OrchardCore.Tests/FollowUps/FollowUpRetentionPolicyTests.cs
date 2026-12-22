using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// How long completed and canceled follow-ups are kept, and which of them have to stay.
/// </summary>
public sealed class FollowUpRetentionPolicyTests
{
    private const string Kind = "ProposalFollowUp";

    [Fact]
    public async Task PurgeBatch_RemovesEndedFollowUps_OlderThanAYearByDefault()
    {
        // Arrange
        await using var store = await FollowUpStoreFixture.CreateAsync();
        await store.SaveAsync(
            Create("completed-old", "1", FollowUpState.Completed, 1, store.UtcNow.AddDays(-366)),
            Create("canceled-old", "2", FollowUpState.Canceled, 1, store.UtcNow.AddDays(-366)),
            Create("completed-recent", "3", FollowUpState.Completed, 1, store.UtcNow.AddDays(-364)),
            Create("active", "4", FollowUpState.Active, 1),
            Create("paused", "5", FollowUpState.Paused, 1));

        // Act
        var purged = await PurgeAsync(store, 200);

        // Assert
        Assert.Equal(2, purged);
        Assert.Equal(["active", "completed-recent", "paused"], (await store.LoadAllAsync()).Keys.Order());
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-5, false)]
    [InlineData(30, true)]
    [InlineData(int.MaxValue, true)]
    public async Task TryGetCutoff_ReadsTheSiteSetting_AndNeverThrows(int days, bool removes)
    {
        // Arrange: an imported setting can be any number.
        await using var store = await FollowUpStoreFixture.CreateAsync();
        store.Settings.RetentionDays = days;
        await using var scope = store.Services.CreateAsyncScope();

        // Act
        var enabled = CreatePolicy(scope.ServiceProvider).TryGetCutoff(store.UtcNow, out var cutoffUtc);

        // Assert
        Assert.Equal(removes, enabled);

        if (removes)
        {
            Assert.Equal(store.UtcNow.AddDays(-Math.Min(days, FollowUpSettings.MaxRetentionDays)), cutoffUtc);
        }
    }

    [Fact]
    public async Task PurgeBatch_KeepsAFollowUpThatReplacesAnOpenOne_AndStillReachesTheOnesBehindIt()
    {
        // Arrange: the open follow-up of proposal 1 is canceled by the queue because the ended ones with the same or a higher
        // sequence replace it. Without them it would be sent.
        await using var store = await FollowUpStoreFixture.CreateAsync();
        var closedUtc = store.UtcNow.AddDays(-400);
        await store.SaveAsync(
            Create("open", "1", FollowUpState.Paused, 5),
            Create("replaces-higher", "1", FollowUpState.Completed, 6, closedUtc),
            Create("replaces-equal", "1", FollowUpState.Canceled, 5, closedUtc),
            Create("older", "1", FollowUpState.Canceled, 4, closedUtc),
            Create("other-kind", "1", FollowUpState.Completed, 9, closedUtc, "RenewalNotice"),
            Create("other-record", "2", FollowUpState.Completed, 9, closedUtc));

        // Act: one at a time, as many times as the nightly task would go on.
        var purged = new List<int>();

        do
        {
            purged.Add(await PurgeAsync(store, 1));
        }
        while (purged[^1] == 1);

        // Assert
        Assert.Equal([1, 1, 1, 0], purged);
        Assert.Equal(["open", "replaces-equal", "replaces-higher"], (await store.LoadAllAsync()).Keys.Order());
    }

    [Fact]
    public async Task PurgeBatch_PagesPastTheOnesItKeeps()
    {
        // Arrange: more kept ones than one query reads, before the one that can go.
        await using var store = await FollowUpStoreFixture.CreateAsync();
        var closedUtc = store.UtcNow.AddDays(-400);
        await store.SaveAsync([
            Create("open", "1", FollowUpState.Active, 1),
            .. Enumerable.Range(0, 250).Select(number => Create($"kept-{number}", "1", FollowUpState.Canceled, number + 2, closedUtc)),
            Create("removed", "2", FollowUpState.Canceled, 1, closedUtc)]);

        // Act
        var purged = await PurgeAsync(store, 10);

        // Assert
        Assert.Equal(1, purged);
        Assert.DoesNotContain("removed", (await store.LoadAllAsync()).Keys);
    }

    private static Task<int> PurgeAsync(FollowUpStoreFixture store, int batchSize)
        => store.InScopeAsync(async services =>
        {
            var policy = CreatePolicy(services);

            Assert.True(policy.TryGetCutoff(store.UtcNow, out var cutoffUtc));

            return await policy.PurgeBatchAsync(cutoffUtc, batchSize, TestContext.Current.CancellationToken);
        });

    private static FollowUpRetentionPolicy CreatePolicy(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<FollowUpRetentionPolicy>(services);

    private static FollowUp Create(string id, string recordId, FollowUpState state, long sequence, DateTime? closedUtc = null, string kind = Kind)
    {
        var createdUtc = new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc);

        return new FollowUp
        {
            ItemId = id,
            Kind = kind,
            Subject = new RecordRef("Proposal", recordId),
            State = state,
            Sequence = sequence,
            CreatedUtc = createdUtc,
            ClosedUtc = closedUtc,
            NextAttemptUtc = createdUtc,
            Steps = [new FollowUpStep { Number = 1, DueUtc = createdUtc }],
        };
    }
}
