using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Drivers;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Moq;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// What the page with the questions takes, and what it asks again.
/// </summary>
public sealed class MoodleQuestionnaireTests
{
    private const string Role = "role:3";

    [Theory]
    [InlineData("learner", false, null, 0)]
    [InlineData("", false, null, 0)]
    [InlineData("owner", false, null, 1)]
    [InlineData("staff", false, null, 1)]
    [InlineData("staff", true, null, 0)]
    [InlineData("staff", false, "staff", 0)]
    public async Task AnAnswer_IsTaken_WhenItIsOneOfThem_AndConfirmedWhenItIsRisky(string answer, bool confirmed, string saved, int errors)
    {
        // Arrange
        var questionnaire = Create(saved);
        var context = PostedFormUpdateModel.CreateContext(Post(Role, answer, confirmed));

        // Act
        await new MoodleQuestionnaireDisplayDriver(new PassThroughStringLocalizer<MoodleQuestionnaireDisplayDriver>()).UpdateAsync(questionnaire, context);

        // Assert
        Assert.Equal(errors, context.Updater.ModelState.ErrorCount);
        Assert.Equal(answer, questionnaire.Posted[Role]);
    }

    [Fact]
    public async Task AQuestionNobodyAsks_IsLeftOut()
    {
        // Arrange
        var questionnaire = Create(saved: null);

        // Act
        await new MoodleQuestionnaireDisplayDriver(new PassThroughStringLocalizer<MoodleQuestionnaireDisplayDriver>()).UpdateAsync(questionnaire, PostedFormUpdateModel.CreateContext(Post("role:99", "learner", false)));

        // Assert
        Assert.Empty(questionnaire.Posted);
    }

    private static MoodleQuestionSetViewModel Post(string key, string answer, bool confirmed)
        => new() { Questions = [new MoodleQuestionViewModel { Key = key, Answer = answer, Confirmed = confirmed }] };

    private static MoodleQuestionnaire Create(string saved)
    {
        var question = new MoodleMappingQuestion(Role, "Teacher") { Options = [new("learner", "Learner"), new("staff", "Staff", "They see every learner.")] };
        var answers = new MoodleAnswers();

        if (saved is not null)
        {
            answers.Values[Role] = saved;
        }

        return new MoodleQuestionnaire
        {
            Resolved = new MoodleResolvedAnswers
            {
                Sections = [new MoodleQuestionSet(Mock.Of<IMoodleMappingSection>(section => section.Name == "Roles" && section.Title == LocalizationSource.Create<MoodleQuestionnaireTests>("Roles")), [question])],
                Saved = answers,
            },
        };
    }
}
