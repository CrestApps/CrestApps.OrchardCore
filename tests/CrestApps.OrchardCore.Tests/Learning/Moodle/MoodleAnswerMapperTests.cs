using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

/// <summary>
/// What a learner answered in Moodle is read from how each question type writes it down, and only kept when Moodle's
/// own readable text says the same.
/// </summary>
public sealed class MoodleAnswerMapperTests
{
    [Fact]
    public void ASingleChoice_IsFoundByItsPlaceInTheShuffledOrder()
    {
        // Arrange
        var mapped = Mapped(SurveyControlNames.SingleChoice, ("11", "Red"), ("12", "Green"), ("13", "Blue"));
        var asked = Asked("Blue", ("_order", "13,11,12"), ("answer", "0"));

        // Act
        var isKnown = MoodleAnswerMapper.TryMap(Question("multichoice"), mapped, asked, out var answer);

        // Assert
        Assert.True(isKnown);
        Assert.Equal(["c13"], answer.Values);
        Assert.Equal(["c13", "c11", "c12"], MoodleAnswerMapper.GetChoiceOrder(Question("multichoice"), mapped, asked));
    }

    [Fact]
    public void SeveralChoices_AreAllFound()
    {
        // Arrange
        var mapped = Mapped(SurveyControlNames.MultipleChoice, ("11", "Red"), ("12", "Green"), ("13", "Blue"));
        var asked = Asked("Blue; Green", ("_order", "13,11,12"), ("choice0", "1"), ("choice1", "0"), ("choice2", "1"));

        // Act
        var isKnown = MoodleAnswerMapper.TryMap(Question("multichoice"), mapped, asked, out var answer);

        // Assert
        Assert.True(isKnown);
        Assert.Equal(["c13", "c12"], answer.Values);
    }

    [Theory]
    [InlineData("Red", "13,11,12", "0")]
    [InlineData("Blue", "13,11,12", "7")]
    [InlineData("Blue", "99,11,12", "0")]
    [InlineData("Blue", null, "0")]
    public void AnAnswerThatDoesNotSayWhatMoodleSays_IsNotUnderstood(string readable, string order, string answered)
    {
        // Arrange
        var mapped = Mapped(SurveyControlNames.SingleChoice, ("11", "Red"), ("12", "Green"), ("13", "Blue"));

        // Act
        var isKnown = MoodleAnswerMapper.TryMap(Question("multichoice"), mapped, Asked(readable, ("_order", order), ("answer", answered)), out var answer);

        // Assert
        Assert.False(isKnown);
        Assert.Null(answer);
    }

    [Theory]
    [InlineData("3,142.5", ".$,", 3142.5)]
    [InlineData("3.142,5", ",$.", 3142.5)]
    [InlineData("-2", null, -2)]
    public void ANumber_IsReadTheWayTheLearnerWroteIt(string written, string separators, double expected)
    {
        // Act
        var isKnown = MoodleAnswerMapper.TryMap(Question("numerical"), Mapped(SurveyControlNames.Number), Asked(written, ("_separators", separators), ("answer", written)), out var answer);

        // Assert
        Assert.True(isKnown);
        Assert.Equal((decimal)expected, answer.Number);
    }

    [Fact]
    public void ANumberWithAUnit_IsNotUnderstood()
        => Assert.False(MoodleAnswerMapper.TryMap(Question("numerical"), Mapped(SurveyControlNames.Number), Asked("12 kg", ("answer", "12 kg")), out _));

    [Fact]
    public void Pairs_AreFoundBothWaysShuffled()
    {
        // Arrange
        var question = Question("match");
        question.Matches = [("cat", "mammal"), ("frog", "amphibian"), ("newt", "amphibian")];
        question.MatchIds = ["1", "2", "3"];
        var mapped = Mapped(SurveyControlNames.Matching, ("a", "mammal"), ("b", "amphibian"));
        mapped.Rows = [new SurveySubQuestion { Id = "r1", Text = "cat" }, new SurveySubQuestion { Id = "r2", Text = "frog" }, new SurveySubQuestion { Id = "r3", Text = "newt" }];
        var asked = Asked("newt -> amphibian; cat -> mammal", ("_stemorder", "3,1,2"), ("_choiceorder", "2,1"), ("sub0", "1"), ("sub1", "2"), ("sub2", "0"));

        // Act
        var isKnown = MoodleAnswerMapper.TryMap(question, mapped, asked, out var answer);

        // Assert
        Assert.True(isKnown);
        Assert.Equal(["r1: ca", "r3: cb"], answer.Rows.OrderBy(row => row.Key, StringComparer.Ordinal).Select(row => $"{row.Key}: {string.Join(',', row.Value)}"));
    }

    [Theory]
    [InlineData("gapselect", "1", "2")]
    [InlineData("ddwtos", "O:8:\"stdClass\":2:{s:9:\"draggroup\";s:1:\"1\";s:8:\"infinite\";i:0;}", "O:8:\"stdClass\":2:{s:9:\"draggroup\";s:1:\"2\";s:8:\"infinite\";i:0;}")]
    public void Blanks_AreFoundWithinTheirGroup(string type, string first, string second)
    {
        // Arrange: the blanks take words of two groups, and each group is shuffled for itself.
        var question = Question(type, "<p>The [[1]] is [[3]].</p>");
        question.Answers = [Choice("cat", first), Choice("dog", first), Choice("black", second), Choice("white", second)];
        var asked = Asked("{dog} {black}", ("_choiceorder1", "2,1"), ("_choiceorder2", "1,2"), ("p1", "1"), ("p2", "1"));

        // Act
        var isKnown = MoodleAnswerMapper.TryMap(question, Mapped(SurveyControlNames.ShortText), asked, out var answer);

        // Assert
        Assert.True(isKnown);
        Assert.Equal(["dog", "black"], answer.Values);
    }

    [Fact]
    public void AQuestionNobodyAnswered_IsKnownToHaveNoAnswer()
    {
        // Act
        var isKnown = MoodleAnswerMapper.TryMap(Question("multichoice"), Mapped(SurveyControlNames.SingleChoice), Asked(null, ("_order", "1,2"), ("answer", "-1")), out var answer);

        // Assert
        Assert.True(isKnown);
        Assert.Null(answer);
    }

    [Fact]
    public void AnAnswerOfAnAttemptThatIsStillOpen_GetsAReadableText()
    {
        // Arrange: Moodle writes it only when the attempt ends.
        var asked = Asked(null, ("_order", "13,11"), ("answer", "0"));

        // Act
        var isKnown = MoodleAnswerMapper.TryMap(Question("multichoice"), Mapped(SurveyControlNames.SingleChoice, ("11", "Red"), ("13", "Blue")), asked, out _);

        // Assert
        Assert.True(isKnown);
        Assert.Equal("Blue", asked.Answer);
    }

    [Fact]
    public async Task TheQuestionsOfAnAttempt_HaveTheLastAnswer_ItsPoints_AndTheCommentOfTheGrader()
    {
        // Arrange
        var source = new Moves.StubRecordSource()
            .Add(MoodleTables.QuizAttempts, "1")
            .Add(MoodleTables.QuestionAttempts, "20", ("quizattemptid", "1"), ("slot", "2"), ("questionid", "7"), ("maxmark", "4"), ("responsesummary", "Second"))
            .Add(MoodleTables.QuestionAttempts, "10", ("quizattemptid", "1"), ("slot", "1"), ("questionid", "6"), ("maxmark", "1"))
            .Add(MoodleTables.QuestionAttemptSteps, "1", ("quizattemptid", "1"), ("questionattemptid", "20"), ("sequencenumber", "0"), ("state", "todo"), ("timecreated", "100"))
            .Add(MoodleTables.QuestionAttemptSteps, "2", ("quizattemptid", "1"), ("questionattemptid", "20"), ("sequencenumber", "1"), ("state", "complete"), ("timecreated", "200"))
            .Add(MoodleTables.QuestionAttemptSteps, "4", ("quizattemptid", "1"), ("questionattemptid", "20"), ("sequencenumber", "3"), ("state", "mangrpartial"), ("fraction", "0.5"), ("timecreated", "400"))
            .Add(MoodleTables.QuestionAttemptSteps, "3", ("quizattemptid", "1"), ("questionattemptid", "20"), ("sequencenumber", "2"), ("state", "needsgrading"), ("timecreated", "300"))
            .Add(MoodleTables.QuestionAttemptStepData, "1", ("quizattemptid", "1"), ("attemptstepid", "1"), ("name", "_order"), ("value", "1,2"))
            .Add(MoodleTables.QuestionAttemptStepData, "2", ("quizattemptid", "1"), ("attemptstepid", "2"), ("name", "answer"), ("value", "Second"))
            .Add(MoodleTables.QuestionAttemptStepData, "3", ("quizattemptid", "1"), ("attemptstepid", "3"), ("name", "-finish"), ("value", "1"))
            .Add(MoodleTables.QuestionAttemptStepData, "4", ("quizattemptid", "1"), ("attemptstepid", "4"), ("name", "-comment"), ("value", "<p>Half of it.</p>"));
        var attempts = new List<MoodleRecord>();

        // Act
        await foreach (var record in source.ReadWithChildrenAsync(MoodleTables.QuizAttempts, MoodleAttemptReader.Tables, TestContext.Current.CancellationToken))
        {
            attempts.Add(record);
        }

        // Assert
        var questions = MoodleAttemptReader.Read(Assert.Single(attempts));
        Assert.Equal(["6", "7"], questions.Select(question => question.QuestionId));
        var essay = questions[1];
        Assert.Equal((2m, 4m, true, false), (essay.Points, essay.MaxPoints, essay.IsGradedByHand, essay.NeedsGrading));
        Assert.Equal("Half of it.", essay.Comment);
        Assert.Equal("Second", essay.Response["answer"]);
        Assert.Equal("1,2", essay.Setup["_order"]);
        Assert.Equal(DateTime.UnixEpoch.AddSeconds(200), essay.AnsweredUtc);
        Assert.False(questions[0].IsAnswered);
        Assert.Null(questions[0].Points);
    }

    private static MoodleQuestion Question(string type, string text = "<p>Which one?</p>")
        => new() { Id = "1", Type = type, Text = text };

    private static MoodleAnswer Choice(string text, string group)
        => new() { Id = text, Text = text, Feedback = group };

    private static SurveyQuestion Mapped(string control, params (string Source, string Text)[] choices)
        => new() { Id = "q", ControlType = control, Choices = [.. choices.Select(choice => new SurveyChoice { Id = "c" + choice.Source, Value = choice.Source, Text = choice.Text })] };

    private static MoodleAttemptQuestion Asked(string readable, params (string Name, string Value)[] values)
        => new()
        {
            Answer = readable,
            Setup = values.Where(value => value.Name[0] == '_' && value.Value is not null).ToDictionary(value => value.Name, value => value.Value),
            Response = values.Where(value => value.Name[0] != '_').ToDictionary(value => value.Name, value => value.Value),
        };
}
