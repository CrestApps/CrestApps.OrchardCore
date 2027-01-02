using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// Makes a question bank of each question category that quizzes draw from.
/// </summary>
internal sealed class MoodleQuestionBanks
{
    private const int MaxTitleLength = 200;

    private readonly IQuestionBankManager _manager;
    private readonly INamedCatalog<QuestionBank> _catalog;
    private readonly BankQuestionStore _questions;
    private readonly Dictionary<string, string> _imported = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleQuestionBanks"/> class.
    /// </summary>
    /// <param name="manager">Saves banks and their questions.</param>
    /// <param name="catalog">Finds banks by name.</param>
    /// <param name="questions">The stored questions.</param>
    public MoodleQuestionBanks(
        IQuestionBankManager manager,
        INamedCatalog<QuestionBank> catalog,
        BankQuestionStore questions)
    {
        _manager = manager;
        _catalog = catalog;
        _questions = questions;
    }

    /// <summary>
    /// Imports every question of a category into its bank. Questions are matched by where they came from, so a later
    /// import updates them.
    /// </summary>
    /// <param name="backup">The backup.</param>
    /// <param name="category">The category.</param>
    /// <param name="keepsChanges">Whether a question stays as it is when somebody changed it here, or nobody changed it
    /// in Moodle.</param>
    /// <returns>The id of the bank, or <see langword="null"/> when it could not be saved.</returns>
    public async Task<string> ImportAsync(MoodleBackup backup, MoodleQuestionCategory category, bool keepsChanges)
    {
        var key = backup.SiteKey + ":" + category.Id;

        if (_imported.TryGetValue(key, out var known))
        {
            return known;
        }

        if (await GetBankIdAsync(backup, category, key) is not { } bankId)
        {
            return null;
        }

        var questions = new List<BankQuestion>();
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var question in category.Questions)
        {
            if (MoodleSurveyQuestions.Map(backup, question) is not { } mapped)
            {
                continue;
            }

            var source = backup.QuestionSource(question.BankEntryId);
            var hash = MoodleContentHash.OfQuestion(backup, question);

            if (keepsChanges &&
                await _questions.FindBySourceAsync(bankId, source) is { } existing &&
                existing.TryGet<MoodleQuestionMark>(out var mark) &&
                (mark.Revision != existing.Revision || mark.Hash == hash))
            {
                continue;
            }

            var imported = await _manager.NewQuestionAsync(bankId, mapped.ControlType);

            imported.Question = mapped;
            imported.SourceIdentifier = source;
            questions.Add(imported);
            hashes[source] = hash;
        }

        await _manager.ImportAsync(bankId, questions);

        foreach (var (source, hash) in hashes)
        {
            if (await _questions.FindBySourceAsync(bankId, source) is { } saved)
            {
                saved.Put(new MoodleQuestionMark { Hash = hash, Revision = saved.Revision });
                await _questions.UpdateAsync(saved);
            }
        }

        return _imported[key] = bankId;
    }

    private async Task<string> GetBankIdAsync(MoodleBackup backup, MoodleQuestionCategory category, string key)
    {
        var name = "moodle-" + MoodleSurveyQuestions.StableId(key).ToLowerInvariant();

        if (await _catalog.FindByNameAsync(name) is { } existing)
        {
            return existing.ItemId;
        }

        var bank = await _manager.NewBankAsync();
        bank.Name = name;
        bank.Title = MoodleImportHandler.Shorten($"{backup.Course.FullName}: {category.Name}", MaxTitleLength);

        return (await _manager.SaveBankAsync(bank, isNew: true)).Succeeded ? bank.ItemId : null;
    }
}
