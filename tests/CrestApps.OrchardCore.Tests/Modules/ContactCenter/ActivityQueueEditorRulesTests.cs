using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Services;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter;

/// <summary>
/// The queue editor tidies what it was given through <see cref="ActivityQueueEditorRules"/> before the queue is
/// validated and saved. These tests pin what the editor did before the rules moved there: skill tags and skill rows are
/// normalized and deduplicated, a queue never overflows to itself, overflow hops are deduplicated and ordered, counts
/// are never negative, and the treatment is trimmed and kept consistent.
/// </summary>
public sealed class ActivityQueueEditorRulesTests
{
    /// <summary>
    /// Skill tags are trimmed and kept once each; skill rows keep one per skill, with the proficiency in range and no
    /// relaxing delay of zero.
    /// </summary>
    [Fact]
    public void Normalize_TidiesTheSkillTagsAndTheSkillRows()
    {
        // Arrange
        var queue = new ActivityQueue
        {
            ItemId = "queue-1",
            RequiredSkills = [" Spanish ", "spanish", "", "Billing"],
            SkillRequirements =
            [
                new QueueSkillRequirement { SkillId = " Spanish ", MinimumProficiency = 9, Required = false, RelaxAfterSeconds = 0 },
                new QueueSkillRequirement { SkillId = "SPANISH", MinimumProficiency = 2 },
                new QueueSkillRequirement { SkillId = "  ", MinimumProficiency = 3 },
                null,
                new QueueSkillRequirement { SkillId = "Billing", MinimumProficiency = -1, RelaxAfterSeconds = 45 },
            ],
        };

        // Act
        ActivityQueueEditorRules.Normalize(queue);

        // Assert
        Assert.Equal(["Spanish", "Billing"], queue.RequiredSkills);
        Assert.Collection(
            queue.SkillRequirements,
            requirement =>
            {
                Assert.Equal("Spanish", requirement.SkillId);
                Assert.Equal(AgentSkill.MaximumProficiency, requirement.MinimumProficiency);
                Assert.False(requirement.Required);
                Assert.Null(requirement.RelaxAfterSeconds);
            },
            requirement =>
            {
                Assert.Equal("Billing", requirement.SkillId);
                Assert.Equal(AgentSkill.MinimumProficiency, requirement.MinimumProficiency);
                Assert.Equal(45, requirement.RelaxAfterSeconds);
            });
    }

    /// <summary>
    /// The overflow queue is trimmed, never the queue itself; hops back to the queue, blank hops and repeats are dropped,
    /// and the hops are ordered by delay, never negative.
    /// </summary>
    [Fact]
    public void Normalize_TidiesTheOverflow()
    {
        // Arrange
        var queue = new ActivityQueue
        {
            ItemId = "queue-1",
            OverflowQueueId = " queue-2 ",
            OverflowAfterSeconds = -5,
            OverflowTargets =
            [
                new QueueOverflowTarget { QueueId = "queue-3", AfterSeconds = 120 },
                new QueueOverflowTarget { QueueId = "QUEUE-1", AfterSeconds = 10 },
                new QueueOverflowTarget { QueueId = " queue-2 ", AfterSeconds = -30 },
                new QueueOverflowTarget { QueueId = "Queue-3", AfterSeconds = 5 },
                new QueueOverflowTarget { QueueId = " " },
                null,
            ],
        };

        // Act
        ActivityQueueEditorRules.Normalize(queue);

        // Assert
        Assert.Equal("queue-2", queue.OverflowQueueId);
        Assert.Equal(0, queue.OverflowAfterSeconds);
        Assert.Equal([("queue-2", 0), ("queue-3", 120)], queue.OverflowTargets.Select(target => (target.QueueId, target.AfterSeconds)));
    }

    /// <summary>
    /// A queue set to overflow to itself, or to nothing, has no overflow queue.
    /// </summary>
    [Theory]
    [InlineData("queue-1")]
    [InlineData("  ")]
    [InlineData(null)]
    public void Normalize_ARequestToOverflowToItselfOrNowhere_KeepsNoOverflowQueue(string overflowQueueId)
    {
        // Arrange
        var queue = new ActivityQueue { ItemId = "queue-1", OverflowQueueId = overflowQueueId };

        // Act
        ActivityQueueEditorRules.Normalize(queue);

        // Assert
        Assert.Null(queue.OverflowQueueId);
    }

    /// <summary>
    /// The limits are never negative.
    /// </summary>
    [Fact]
    public void Normalize_KeepsTheLimitsAtZeroOrMore()
    {
        // Arrange
        var queue = new ActivityQueue { MaxQueueSize = -1, MaxWaitSeconds = -60, FirstResponseTargetSeconds = -10 };

        // Act
        ActivityQueueEditorRules.Normalize(queue);

        // Assert
        Assert.Equal((0, 0, 0), (queue.MaxQueueSize, queue.MaxWaitSeconds, queue.FirstResponseTargetSeconds));
    }

    /// <summary>
    /// The treatment's texts are trimmed, empty ones are none, its delays are never negative and the longest estimate is
    /// never below the shortest.
    /// </summary>
    [Fact]
    public void Normalize_TidiesTheTreatment()
    {
        // Arrange
        var queue = new ActivityQueue
        {
            Treatment = new QueueTreatmentSettings
            {
                WelcomeMessage = "  Thanks for calling.  ",
                AnnouncementIntervalSeconds = -1,
                AnnouncePosition = true,
                AnnounceEstimatedWait = true,
                HoldMusicMediaId = "   ",
                CallbackDtmfKey = " 1 ",
                CallbackOfferAfterSeconds = -20,
                MinimumEstimateSeconds = 120,
                MaximumEstimateSeconds = 60,
                AverageHandleTimeSeconds = -3,
            },
        };

        // Act
        ActivityQueueEditorRules.Normalize(queue);

        // Assert
        var treatment = queue.Treatment;
        Assert.Equal("Thanks for calling.", treatment.WelcomeMessage);
        Assert.Equal(0, treatment.AnnouncementIntervalSeconds);
        Assert.True(treatment.AnnouncePosition);
        Assert.True(treatment.AnnounceEstimatedWait);
        Assert.Null(treatment.HoldMusicMediaId);
        Assert.Equal("1", treatment.CallbackDtmfKey);
        Assert.Equal(0, treatment.CallbackOfferAfterSeconds);
        Assert.Equal(120, treatment.MinimumEstimateSeconds);
        Assert.Equal(120, treatment.MaximumEstimateSeconds);
        Assert.Equal(0, treatment.AverageHandleTimeSeconds);
    }

    /// <summary>
    /// A blank callback key is no callback key.
    /// </summary>
    [Fact]
    public void Normalize_ABlankCallbackKey_IsNone()
    {
        // Arrange
        var queue = new ActivityQueue { Treatment = new QueueTreatmentSettings { CallbackDtmfKey = "  " } };

        // Act
        ActivityQueueEditorRules.Normalize(queue);

        // Assert
        Assert.Null(queue.Treatment.CallbackDtmfKey);
    }
}
