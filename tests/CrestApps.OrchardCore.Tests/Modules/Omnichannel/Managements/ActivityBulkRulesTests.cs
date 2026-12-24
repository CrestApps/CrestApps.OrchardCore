using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;

/// <summary>
/// The Manage Activities bulk actions' rules, which moved from <c>ActivitiesController</c> into
/// <see cref="ActivityBulkRules"/>. These pin what the page did before the move: a bulk action changes only activities
/// that are not being worked or done, and never one the dialer is working right now, as the dialer's own queue says.
/// </summary>
public sealed class ActivityBulkRulesTests
{
    /// <summary>
    /// Activities that have not been worked to an end, or that failed or were cancelled, may be changed in bulk.
    /// </summary>
    [Theory]
    [InlineData(ActivityStatus.NotStated)]
    [InlineData(ActivityStatus.Scheduled)]
    [InlineData(ActivityStatus.Pending)]
    [InlineData(ActivityStatus.AwaitingAgentResponse)]
    [InlineData(ActivityStatus.Failed)]
    [InlineData(ActivityStatus.Cancelled)]
    public void IsBulkManageable_WhenTheActivityIsOpenFailedOrCancelled_ReturnsTrue(ActivityStatus status)
    {
        // Act
        var manageable = ActivityBulkRules.IsBulkManageable(new OmnichannelActivity { Status = status });

        // Assert
        Assert.True(manageable);
    }

    /// <summary>
    /// Activities being worked, done or purged are left alone, and so is a missing activity.
    /// </summary>
    [Theory]
    [InlineData(ActivityStatus.AwaitingCustomerAnswer)]
    [InlineData(ActivityStatus.Completed)]
    [InlineData(ActivityStatus.Reserved)]
    [InlineData(ActivityStatus.Dialing)]
    [InlineData(ActivityStatus.InProgress)]
    [InlineData(ActivityStatus.Purged)]
    public void IsBulkManageable_WhenTheActivityIsWorkedOrDone_ReturnsFalse(ActivityStatus status)
    {
        // Act
        var manageable = ActivityBulkRules.IsBulkManageable(new OmnichannelActivity { Status = status });

        // Assert
        Assert.False(manageable);
        Assert.False(ActivityBulkRules.IsBulkManageable(null));
    }

    /// <summary>
    /// The activities the dialer says it is working are taken out of the bulk action, and only those.
    /// </summary>
    [Fact]
    public async Task RemoveDialerWorkInFlightAsync_TakesOutOnlyTheActivitiesTheDialerIsWorking()
    {
        // Arrange
        var activities = Activities("a1", "a2", "a3");
        var asked = new List<string>();
        var dialer = new Mock<IActivityDialerContributor>();
        dialer
            .Setup(contributor => contributor.GetActivitiesInFlightAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<string>, CancellationToken>((ids, _) => asked.AddRange(ids))
            .ReturnsAsync(new HashSet<string>(StringComparer.Ordinal) { "a2" });

        // Act
        var removed = await ActivityBulkRules.RemoveDialerWorkInFlightAsync([dialer.Object], activities, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, removed);
        Assert.Equal(["a1", "a3"], activities.Select(activity => activity.ItemId));
        Assert.Equal(["a1", "a2", "a3"], asked);
        dialer.Verify(contributor => contributor.GetActivitiesInFlightAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// Without a dialer, or with no activity, nothing is taken out and the dialer isn't asked.
    /// </summary>
    [Fact]
    public async Task RemoveDialerWorkInFlightAsync_WithoutADialerOrActivities_TakesOutNothing()
    {
        // Arrange
        var activities = Activities("a1");
        var dialer = new Mock<IActivityDialerContributor>();

        // Act
        var withoutDialer = await ActivityBulkRules.RemoveDialerWorkInFlightAsync([], activities, TestContext.Current.CancellationToken);
        var withoutActivities = await ActivityBulkRules.RemoveDialerWorkInFlightAsync([dialer.Object], [], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, withoutDialer);
        Assert.Equal(0, withoutActivities);
        Assert.Single(activities);
        dialer.Verify(contributor => contributor.GetActivitiesInFlightAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// When the dialer is working none of them, every activity stays in the bulk action.
    /// </summary>
    [Fact]
    public async Task RemoveDialerWorkInFlightAsync_WhenTheDialerIsWorkingNone_KeepsEveryActivity()
    {
        // Arrange
        var activities = Activities("a1", "a2");
        var dialer = new Mock<IActivityDialerContributor>();
        dialer
            .Setup(contributor => contributor.GetActivitiesInFlightAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HashSet<string>());

        // Act
        var removed = await ActivityBulkRules.RemoveDialerWorkInFlightAsync([dialer.Object], activities, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, removed);
        Assert.Equal(2, activities.Count);
    }

    private static List<OmnichannelActivity> Activities(params string[] ids)
        => [.. ids.Select(id => new OmnichannelActivity { ItemId = id, Status = ActivityStatus.NotStated })];
}
