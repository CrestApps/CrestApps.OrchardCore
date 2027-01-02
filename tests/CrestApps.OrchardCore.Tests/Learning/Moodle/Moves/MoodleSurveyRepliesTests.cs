using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// The answers to feedbacks and choices. An anonymous one has lost who gave it before anything else sees it.
/// </summary>
public sealed class MoodleSurveyRepliesTests
{
    [Fact]
    public async Task AnonymousReplies_CarryNoPerson_NoId_AndNoTimeOfTheirOwn()
    {
        // Arrange
        var source = new StubRecordSource()
            .Add(MoodleTables.Feedbacks, "4", ("coursemoduleid", "6"), ("anonymous", "1"))
            .Add(MoodleTables.FeedbackCompletions, "31", ("coursemoduleid", "6"), ("courseid", "2"), ("userid", "77"), ("timemodified", "1000"), ("anonymous_response", "1"))
            .Add(MoodleTables.FeedbackCompletions, "32", ("coursemoduleid", "6"), ("courseid", "2"), ("userid", "78"), ("timemodified", "2000"), ("anonymous_response", "1"))
            .Add(MoodleTables.FeedbackValues, "1", ("coursemoduleid", "6"), ("completed", "31"), ("item", "5"), ("value", "Late"))
            .Add(MoodleTables.FeedbackValues, "2", ("coursemoduleid", "6"), ("completed", "32"), ("item", "5"), ("value", "Fine"));

        // Act
        var replies = await ReadAsync(source, MoodleTables.FeedbackCompletions);

        // Assert
        Assert.Equal(["anonymous:6:1", "anonymous:6:2"], replies.Select(reply => reply.Id));
        Assert.All(replies, reply => Assert.True(MoodleSurveyReplies.IsAnonymous(reply)));
        var all = replies[0].Children;
        Assert.Equal(["Fine", "Late"], all.Select(reply => reply.Get("answer:5")).Order(StringComparer.Ordinal));
        Assert.All(all, reply => Assert.Equal("2000", reply.Get("timemodified")));
        var everything = replies.Concat(all).SelectMany(reply => reply.Values.Values.Append(reply.Id)).ToList();
        Assert.DoesNotContain(everything, value => value is "77" or "78" or "31" or "32" or "1000");
    }

    [Fact]
    public async Task OneAnonymousReplyAmongNamedOnes_IsHiddenToo()
    {
        // Arrange: the feedback was anonymous once.
        var source = new StubRecordSource()
            .Add(MoodleTables.Feedbacks, "4", ("coursemoduleid", "6"), ("anonymous", "2"))
            .Add(MoodleTables.FeedbackCompletions, "31", ("coursemoduleid", "6"), ("userid", "77"), ("timemodified", "1000"), ("anonymous_response", "1"))
            .Add(MoodleTables.FeedbackCompletions, "32", ("coursemoduleid", "6"), ("userid", "78"), ("timemodified", "2000"), ("anonymous_response", "2"));

        // Act
        var replies = await ReadAsync(source, MoodleTables.FeedbackCompletions);

        // Assert
        Assert.Equal(["32 78", "anonymous:6:1 "], replies.Select(reply => $"{reply.Id} {reply.Get("userid")}"));
    }

    [Fact]
    public async Task AChoiceOfSeveralOptions_IsOneReply_AndNamesWhoGaveIt()
    {
        // Arrange: Moodle has a row for each option, and "anonymous results" only hides names from other learners.
        var source = new StubRecordSource()
            .Add(MoodleTables.Choices, "1", ("coursemoduleid", "7"), ("publish", "0"))
            .Add(MoodleTables.ChoiceAnswers, "1", ("coursemoduleid", "7"), ("userid", "77"), ("optionid", "3"), ("timemodified", "10"))
            .Add(MoodleTables.ChoiceAnswers, "2", ("coursemoduleid", "7"), ("userid", "78"), ("optionid", "4"), ("timemodified", "11"))
            .Add(MoodleTables.ChoiceAnswers, "3", ("coursemoduleid", "7"), ("userid", "77"), ("optionid", "5"), ("timemodified", "10"));

        // Act
        var replies = await ReadAsync(source, MoodleTables.ChoiceAnswers);

        // Assert
        Assert.Equal(["1 77 3|5 3", "2 78 4 "], replies.Select(reply => $"{reply.Id} {reply.Get("userid")} {reply.Get(MoodleSurveyReplies.Answer)} {reply.Get(MoodleSurveyReplies.OtherRows)}"));
    }

    [Fact]
    public void AReplyToTheSameQuestions_BecomesAnswers_AndOtherwiseText()
    {
        // Arrange
        var survey = new MoodleSurvey();
        survey.Questions.Add(new MoodleSurveyQuestion("Which day?", MoodleSurveyQuestionKind.SingleChoice, ["Monday", "Friday"], true) { SourceId = "5", OptionSources = ["1", "2"] });
        survey.Questions.Add(new MoodleSurveyQuestion("How long?", MoodleSurveyQuestionKind.Number, [], false) { SourceId = "6" });
        var reply = new MoodleRecord("x", "1", new Dictionary<string, string> { ["answer:5"] = "2", ["answer:6"] = "4.50" });
        var page = new SurveyPage { Id = "p" };
        page.Questions.Add(new SurveyQuestion { Id = MoodleSurveys.GetQuestionId(0), ControlType = SurveyControlNames.SingleChoice, Choices = [new SurveyChoice { Id = MoodleSurveys.GetChoiceId(0, 0) }, new SurveyChoice { Id = MoodleSurveys.GetChoiceId(0, 1) }] });
        page.Questions.Add(new SurveyQuestion { Id = MoodleSurveys.GetQuestionId(1), ControlType = SurveyControlNames.Number });
        var definition = new SurveyDefinition { Pages = [page] };
        var same = new SurveyResponse();
        var other = new SurveyResponse();

        // Act
        var isSame = MoodleReplyMapper.Apply(same, reply, survey, definition);
        page.Questions[0].Choices.RemoveAt(1);
        var isOther = MoodleReplyMapper.Apply(other, reply, survey, definition);

        // Assert
        Assert.True(isSame);
        Assert.Equal([MoodleSurveys.GetChoiceId(0, 1)], same.Answers[MoodleSurveys.GetQuestionId(0)].Values);
        Assert.Equal(4.5m, same.Answers[MoodleSurveys.GetQuestionId(1)].Number);
        Assert.False(isOther);
        Assert.Empty(other.Answers);
        Assert.Equal(["Which day? Friday", "How long? 4.5"], other.Transcript.Select(entry => $"{entry.Question} {entry.Answer}"));
        Assert.Equal(MoodleReplyMapper.Describe(reply, survey), MoodleReplyMapper.Describe(same, survey));
        Assert.Equal(MoodleReplyMapper.Describe(reply, survey), MoodleReplyMapper.Describe(other, survey));
    }

    private static async Task<List<MoodleRecord>> ReadAsync(StubRecordSource source, string kind)
    {
        var replies = new List<MoodleRecord>();

        await foreach (var reply in MoodleSurveyReplies.ReadAsync(source, kind, TestContext.Current.CancellationToken))
        {
            replies.Add(reply);
        }

        return replies;
    }
}
