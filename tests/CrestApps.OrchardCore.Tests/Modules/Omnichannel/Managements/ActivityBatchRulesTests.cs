using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;

/// <summary>
/// The Load Activities page's rules for starting and removing a load, which moved from <c>ActivityBatchesController</c>
/// into <see cref="ActivityBatchRules"/>. These pin what the page did before the move: a load runs once and never twice
/// at the same time; a new load starts from the beginning and records who started it and when; a batch being loaded is
/// never removed; and a loaded batch is removed only with Delete loaded activity batches.
/// </summary>
public sealed class ActivityBatchRulesTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 8, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// A new batch may be loaded; a loaded one is refused as already loaded, and a started or loading one as loading.
    /// </summary>
    [Theory]
    [InlineData(OmnichannelActivityBatchStatus.New, nameof(ActivityBatchLoadRefusal.None))]
    [InlineData(OmnichannelActivityBatchStatus.Loaded, nameof(ActivityBatchLoadRefusal.AlreadyLoaded))]
    [InlineData(OmnichannelActivityBatchStatus.Started, nameof(ActivityBatchLoadRefusal.Loading))]
    [InlineData(OmnichannelActivityBatchStatus.Loading, nameof(ActivityBatchLoadRefusal.Loading))]
    public void GetLoadRefusal_FollowsTheBatchsStatus(OmnichannelActivityBatchStatus status, string expected)
    {
        // Arrange
        var batch = new OmnichannelActivityBatch { Status = status };

        // Act
        var refusal = ActivityBatchRules.GetLoadRefusal(batch);

        // Assert
        Assert.Equal(Enum.Parse<ActivityBatchLoadRefusal>(expected), refusal);
    }

    /// <summary>
    /// Starting a load clears what the last load recorded and records who started this one and when.
    /// </summary>
    [Fact]
    public void MarkStarted_StartsFromTheBeginningAndRecordsWhoStartedIt()
    {
        // Arrange
        var batch = new OmnichannelActivityBatch
        {
            Status = OmnichannelActivityBatchStatus.New,
            LoadError = "The source was unreachable.",
            LoadHeartbeatUtc = _now.AddHours(-3),
            LoadCursor = 42,
            LoadResumeCount = 2,
            LoadStartedById = "old-id",
            LoadStartedByUsername = "old",
        };

        // Act
        ActivityBatchRules.MarkStarted(batch, "ana-id", "ana", _now);

        // Assert
        Assert.Equal(OmnichannelActivityBatchStatus.Started, batch.Status);
        Assert.Equal(_now, batch.LoadStartedUtc);
        Assert.Equal("ana-id", batch.LoadStartedById);
        Assert.Equal("ana", batch.LoadStartedByUsername);
        Assert.Null(batch.LoadError);
        Assert.Null(batch.LoadHeartbeatUtc);
        Assert.Null(batch.LoadCursor);
        Assert.Equal(0, batch.LoadResumeCount);
    }

    /// <summary>
    /// A batch that is started or loading is never removed, even by someone allowed to remove loaded batches.
    /// </summary>
    [Theory]
    [InlineData(OmnichannelActivityBatchStatus.Started)]
    [InlineData(OmnichannelActivityBatchStatus.Loading)]
    public async Task GetDeleteRefusalAsync_WhenTheBatchIsBeingLoaded_RefusesIt(OmnichannelActivityBatchStatus status)
    {
        // Arrange
        var authorization = TestSecurity.Granting(OmnichannelConstants.Permissions.DeleteLoadedActivityBatches);
        var batch = new OmnichannelActivityBatch { Status = status };

        // Act
        var refusal = await ActivityBatchRules.GetDeleteRefusalAsync(authorization, TestSecurity.User("ana"), batch);

        // Assert
        Assert.Equal(ActivityBatchDeleteRefusal.Loading, refusal);
    }

    /// <summary>
    /// A loaded batch is removed only by someone with Delete loaded activity batches.
    /// </summary>
    [Theory]
    [InlineData(true, nameof(ActivityBatchDeleteRefusal.None))]
    [InlineData(false, nameof(ActivityBatchDeleteRefusal.LoadedNotAllowed))]
    public async Task GetDeleteRefusalAsync_WhenTheBatchIsLoaded_NeedsTheDeleteLoadedPermission(bool granted, string expected)
    {
        // Arrange
        var authorization = granted
            ? TestSecurity.Granting(OmnichannelConstants.Permissions.DeleteLoadedActivityBatches)
            : TestSecurity.Granting();
        var batch = new OmnichannelActivityBatch { Status = OmnichannelActivityBatchStatus.Loaded };

        // Act
        var refusal = await ActivityBatchRules.GetDeleteRefusalAsync(authorization, TestSecurity.User("ana"), batch);

        // Assert
        Assert.Equal(Enum.Parse<ActivityBatchDeleteRefusal>(expected), refusal);
    }

    /// <summary>
    /// A batch that was never loaded is removed without the Delete loaded activity batches permission.
    /// </summary>
    [Fact]
    public async Task GetDeleteRefusalAsync_WhenTheBatchIsNew_LetsItBeRemoved()
    {
        // Arrange
        var batch = new OmnichannelActivityBatch { Status = OmnichannelActivityBatchStatus.New };

        // Act
        var refusal = await ActivityBatchRules.GetDeleteRefusalAsync(TestSecurity.Granting(), TestSecurity.User("ana"), batch);

        // Assert
        Assert.Equal(ActivityBatchDeleteRefusal.None, refusal);
    }
}
