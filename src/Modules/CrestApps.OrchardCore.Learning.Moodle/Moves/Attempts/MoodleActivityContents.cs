using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// What the quizzes and surveys of a source ask, next to what it becomes here. The records of learners come activity by
/// activity, so only the course that is read at the moment is kept.
/// </summary>
internal sealed class MoodleActivityContents
{
    private readonly IMoodleRecordSource _source;
    private string _courseId;
    private string _moduleId;
    private MoodleBackup _backup;
    private Dictionary<string, MoodleQuestion> _questions = [];
    private Dictionary<string, SurveyQuestion> _mapped = [];

    private MoodleActivityContents(IMoodleRecordSource source)
    {
        _source = source;
    }

    /// <summary>
    /// Gets the contents of a source.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>The contents.</returns>
    public static Task<MoodleActivityContents> GetAsync(IMoodleRecordSource source)
        => source.RememberAsync("activity contents", source => Task.FromResult(new MoodleActivityContents(source)));

    /// <summary>
    /// Turns to an activity.
    /// </summary>
    /// <param name="courseId">The course in Moodle.</param>
    /// <param name="moduleId">The course module of the activity.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The activity, or <see langword="null"/> when the backup of the course doesn't have it.</returns>
    public async Task<MoodleActivity> OpenAsync(string courseId, string moduleId, CancellationToken cancellationToken)
    {
        if (_courseId != courseId)
        {
            _backup = (await _source.ReadCourseAsync(courseId, cancellationToken))?.Backup;
            _questions = (_backup?.QuestionCategories ?? [])
                .SelectMany(category => category.Questions)
                .Where(question => question.Id is not null)
                .DistinctBy(question => question.Id, StringComparer.Ordinal)
                .ToDictionary(question => question.Id, StringComparer.Ordinal);
            _courseId = courseId;
            _moduleId = null;
        }

        if (_moduleId != moduleId)
        {
            _mapped = new Dictionary<string, SurveyQuestion>(StringComparer.Ordinal);
            _moduleId = moduleId;
        }

        return _backup?.FindActivity(moduleId);
    }

    /// <summary>
    /// Finds a question of the quiz. Only the version that was imported is found: an older one may have asked something
    /// else.
    /// </summary>
    /// <param name="questionId">The id of the version that was asked.</param>
    /// <returns>The question and what it became, or <see langword="null"/> for both.</returns>
    public (MoodleQuestion Question, SurveyQuestion Mapped) FindQuestion(string questionId)
    {
        if (questionId is null || !_questions.TryGetValue(questionId, out var question))
        {
            return default;
        }

        if (!_mapped.TryGetValue(questionId, out var mapped))
        {
            var slot = _backup.FindActivity(_moduleId)?.Slots.FirstOrDefault(slot => slot.BankEntryId == question.BankEntryId);

            _mapped[questionId] = mapped = MoodleSurveyQuestions.Map(_backup, question, slot?.MaxMark);
        }

        return mapped is null ? default : (question, mapped);
    }
}
