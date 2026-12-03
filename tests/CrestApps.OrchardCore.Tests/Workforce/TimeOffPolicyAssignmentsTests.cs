using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Workforce;

/// <summary>
/// Pins what the worker's time-off page moved into <see cref="TimeOffPolicyAssignments"/>: assigning a policy to the worker
/// alone and taking it away change only that worker's own assignments, and the policy is saved only when it is valid.
/// </summary>
public sealed class TimeOffPolicyAssignmentsTests
{
    /// <summary>
    /// Assigning adds one assignment for the worker with the given days, validates the policy, then saves it.
    /// </summary>
    [Fact]
    public async Task AssignAsync_ValidPolicy_AddsTheAssignmentAndSaves()
    {
        // Arrange
        var manager = Manager(valid: true);
        var policy = new TimeOffPolicy { ItemId = "policy-1", Name = "Vacation" };
        policy.Assignments.Add(new TimeOffPolicyAssignment { TeamId = "team-1" });

        // Act
        var validation = await TimeOffPolicyAssignments.AssignAsync(manager.Object, policy, "worker-1", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(validation.Succeeded);
        Assert.Equal(2, policy.Assignments.Count);
        var added = policy.Assignments[1];
        Assert.Equal(("worker-1", (string)null, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)), (added.WorkerId, added.TeamId, added.EffectiveFrom.Value, added.EffectiveTo.Value));
        manager.Verify(value => value.ValidateAsync(policy, It.IsAny<CancellationToken>()), Times.Once);
        manager.Verify(value => value.UpdateAsync(policy, It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// A policy that is not valid after the change is not saved, and its errors are returned for the page to show.
    /// </summary>
    [Fact]
    public async Task AssignAsync_InvalidPolicy_IsNotSaved()
    {
        // Arrange
        var manager = Manager(valid: false);
        var policy = new TimeOffPolicy { ItemId = "policy-1", Name = "Vacation" };

        // Act
        var validation = await TimeOffPolicyAssignments.AssignAsync(manager.Object, policy, "worker-1", null, null, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(validation.Succeeded);
        Assert.Equal(["The policy overlaps another one."], validation.Errors.Select(error => error.ErrorMessage));
        manager.Verify(value => value.UpdateAsync(It.IsAny<TimeOffPolicy>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// Taking the policy away removes every assignment to the worker alone, and only those: the worker's teams and other
    /// workers keep theirs; then the valid policy is saved.
    /// </summary>
    [Fact]
    public async Task UnassignAsync_RemovesOnlyTheWorkersOwnAssignments()
    {
        // Arrange
        var manager = Manager(valid: true);
        var policy = new TimeOffPolicy { ItemId = "policy-1", Name = "Vacation" };
        policy.Assignments.Add(new TimeOffPolicyAssignment { WorkerId = "worker-1", EffectiveTo = new DateOnly(2025, 12, 31) });
        policy.Assignments.Add(new TimeOffPolicyAssignment { TeamId = "team-1" });
        policy.Assignments.Add(new TimeOffPolicyAssignment { WorkerId = "worker-2" });
        policy.Assignments.Add(new TimeOffPolicyAssignment { WorkerId = "worker-1", EffectiveFrom = new DateOnly(2026, 1, 1) });

        // Act
        var (removed, validation) = await TimeOffPolicyAssignments.UnassignAsync(manager.Object, policy, "worker-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, removed);
        Assert.True(validation.Succeeded);
        Assert.Equal([("team-1", null), (null, "worker-2")], policy.Assignments.Select(assignment => (assignment.TeamId, assignment.WorkerId)));
        manager.Verify(value => value.UpdateAsync(policy, It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// When the policy is not valid after the change, it is not saved.
    /// </summary>
    [Fact]
    public async Task UnassignAsync_InvalidPolicy_IsNotSaved()
    {
        // Arrange
        var manager = Manager(valid: false);
        var policy = new TimeOffPolicy { ItemId = "policy-1", Name = "Vacation" };
        policy.Assignments.Add(new TimeOffPolicyAssignment { WorkerId = "worker-1" });

        // Act
        var (removed, validation) = await TimeOffPolicyAssignments.UnassignAsync(manager.Object, policy, "worker-1", TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, removed);
        Assert.False(validation.Succeeded);
        manager.Verify(value => value.UpdateAsync(It.IsAny<TimeOffPolicy>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static Mock<ITimeOffPolicyManager> Manager(bool valid)
    {
        var manager = new Mock<ITimeOffPolicyManager>();
        manager
            .Setup(value => value.ValidateAsync(It.IsAny<TimeOffPolicy>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                var result = new ValidationResultDetails();

                if (!valid)
                {
                    result.Fail(new ValidationResult("The policy overlaps another one."));
                }

                return ValueTask.FromResult(result);
            });
        manager
            .Setup(value => value.UpdateAsync(It.IsAny<TimeOffPolicy>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        return manager;
    }
}
