using System.Globalization;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.ViewModels;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Lists.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Reads and writes a course item's settings (its <see cref="CourseItemPart"/>) as the item editor's Course item card
/// does, for the editor and the authoring AI tools alike: how it completes, time, grading, pass mark, gradebook category,
/// free preview, self-reported results and when it opens (after another item, from a date, days after enrollment, or
/// only for some people). The kind comes from the type's part settings, else from the item.
/// </summary>
public sealed class CourseItemSettingsEditor
{
    private readonly CourseEditorOptions _editorOptions;
    private readonly CourseItemKindOptions _kindOptions;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseItemSettingsEditor"/> class.
    /// </summary>
    public CourseItemSettingsEditor(
        CourseEditorOptions editorOptions,
        IOptions<CourseItemKindOptions> kindOptions,
        ILocalClock localClock,
        IStringLocalizer<CourseItemSettingsEditor> stringLocalizer)
    {
        _editorOptions = editorOptions;
        _kindOptions = kindOptions.Value;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Finds the kind of a course item: the one its type's part settings name, else the item's own.
    /// </summary>
    /// <param name="part">The item's part.</param>
    /// <param name="settings">The part's settings on the item's type.</param>
    /// <returns>The kind, or <see langword="null"/>.</returns>
    public CourseItemKindDescriptor FindKind(CourseItemPart part, CourseItemPartSettings settings)
        => _kindOptions.Find(settings?.Kind ?? part?.Kind);

    /// <summary>
    /// Gets the id of the course that contains the item.
    /// </summary>
    /// <param name="item">The course item.</param>
    /// <returns>The course id, or <see langword="null"/>.</returns>
    public static string CourseIdOf(ContentItem item)
        => item is not null && item.TryGet<ContainedPart>(out var contained) ? contained.ListContentItemId : null;

    /// <summary>
    /// Fills the editor's values from the stored item; the opening date is in the user's time zone.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="part">The item's part.</param>
    /// <param name="settings">The part's settings on the item's type.</param>
    /// <returns>A task.</returns>
    public async Task FillAsync(CourseItemPartViewModel model, CourseItemPart part, CourseItemPartSettings settings)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(part);

        var kind = FindKind(part, settings);
        var mode = string.IsNullOrEmpty(part.CompletionMode) ? settings?.DefaultCompletionMode ?? kind?.DefaultCompletionMode : part.CompletionMode;
        var after = part.ReleaseRules.FirstOrDefault(rule => rule.Name == LearningRuleNames.ItemCompleted);
        var from = part.ReleaseRules.FirstOrDefault(rule => rule.Name == LearningRuleNames.Date)?.Get("FromUtc");
        var days = part.ReleaseRules.FirstOrDefault(rule => rule.Name == LearningRuleNames.DaysAfterEnrollment)?.Get("Days");
        var people = part.ReleaseRules.FirstOrDefault(rule => rule.Name == LearningRuleNames.People);

        model.KindDisplayName = kind?.DisplayName?.Value ?? settings?.Kind ?? part.Kind;
        model.ProducesGrade = kind?.ProducesGrade ?? false;
        model.DecidesPass = kind?.DecidesPass == true;
        model.Inline = kind?.Inline == true;
        model.CompletionMode = mode;
        model.MinimumMinutes = part.MinimumMinutes;
        model.EstimatedMinutes = part.EstimatedMinutes;
        model.Gradable = part.Gradable;
        model.Weight = part.Weight;
        model.PassMark = part.PassMark;
        model.FreePreview = part.FreePreview;
        model.AllowSelfReported = part.AllowSelfReported;
        model.AfterItemId = after?.Get("ItemId");
        model.AfterMinimumScore = decimal.TryParse(after?.Get("MinimumScore"), NumberStyles.Number, CultureInfo.InvariantCulture, out var score) ? score : null;
        model.OpensDaysAfterEnrollment = int.TryParse(days, NumberStyles.Integer, CultureInfo.InvariantCulture, out var opensDays) ? opensDays : null;
        model.RestrictedUserIds = [.. PeopleReleaseRule.UserIds(people)];
        model.RestrictedAudience = people?.Get("Audience");
        model.GradeCategoryId = part.GradeCategoryId;

        if (from is not null && DateTime.TryParse(from, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var fromUtc))
        {
            model.OpensFrom = (await _localClock.ConvertToLocalAsync(DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc))).DateTime;
        }
    }

    /// <summary>
    /// Checks the posted values and writes them to the item's part, as the editor's save does.
    /// </summary>
    /// <param name="part">The item's part.</param>
    /// <param name="model">The posted values.</param>
    /// <param name="settings">The part's settings on the item's type.</param>
    /// <returns>The errors; none when the values are valid.</returns>
    public async Task<IReadOnlyList<CourseEditorError>> UpdateAsync(CourseItemPart part, CourseItemPartViewModel model, CourseItemPartSettings settings)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(model);

        var errors = new List<CourseEditorError>();
        var kind = FindKind(part, settings);

        // Text shown in place is never completed, graded or required.
        if (kind?.Inline == true)
        {
            model.CompletionMode = null;
            model.Gradable = false;
            model.MinimumMinutes = null;
        }
        else if (kind is not null && !kind.Supports(model.CompletionMode))
        {
            errors.Add(new(nameof(model.CompletionMode), S["Choose how the item is completed."]));
        }
        else if (kind is not null && !kind.Allows(model.CompletionMode, model.Gradable))
        {
            errors.Add(new(nameof(model.CompletionMode), S["A gradable item of this kind completes when it is graded, so its grade reaches the course grade."]));
        }

        if (model.PassMark is < 0 or > 100 || model.AfterMinimumScore is < 0 or > 100)
        {
            errors.Add(new(nameof(model.PassMark), S["Scores are percentages from 0 to 100."]));
        }

        if (model.CompletionMode == CompletionModes.MinimumTime && model.MinimumMinutes is not > 0)
        {
            errors.Add(new(nameof(model.MinimumMinutes), S["Give the minimum time, in minutes."]));
        }

        if (model.Weight < 0)
        {
            errors.Add(new(nameof(model.Weight), S["The weight cannot be negative."]));
        }

        part.Kind = settings?.Kind ?? part.Kind;
        part.CompletionMode = model.CompletionMode;
        part.MinimumMinutes = model.MinimumMinutes is > 0 ? model.MinimumMinutes : null;
        part.EstimatedMinutes = model.EstimatedMinutes is > 0 ? model.EstimatedMinutes : null;
        part.Gradable = model.Gradable;
        part.Weight = model.Weight;

        // A kind that decides its own pass, such as a quiz with its survey's score bands and pass mark, keeps no second
        // pass mark that could disagree with it.
        part.PassMark = kind?.DecidesPass == true ? null : model.PassMark;
        part.FreePreview = model.FreePreview;

        // Only a category of the item's course is kept; the course is the list that contains the item.
        var categories = await _editorOptions.GetGradeCategoriesAsync(CourseIdOf(part.ContentItem));
        part.GradeCategoryId = categories.Any(category => category.Id == model.GradeCategoryId) ? model.GradeCategoryId : null;
        part.AllowSelfReported = model.AllowSelfReported;

        var rules = part.ReleaseRules
            .Where(rule => rule.Name is not (LearningRuleNames.ItemCompleted or LearningRuleNames.Date or LearningRuleNames.DaysAfterEnrollment or LearningRuleNames.People))
            .ToList();
        var restrictedUsers = (model.RestrictedUserIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id.Trim()).Distinct(StringComparer.Ordinal).ToArray();

        if (restrictedUsers.Length > 0 || !string.IsNullOrWhiteSpace(model.RestrictedAudience))
        {
            var rule = new LearningRuleSettings { Name = LearningRuleNames.People };

            if (restrictedUsers.Length > 0)
            {
                rule.Values["UserIds"] = string.Join(",", restrictedUsers);
            }

            if (!string.IsNullOrWhiteSpace(model.RestrictedAudience))
            {
                rule.Values["Audience"] = model.RestrictedAudience.Trim();
            }

            rules.Add(rule);
        }

        if (!string.IsNullOrEmpty(model.AfterItemId) && model.AfterItemId != part.ContentItem.ContentItemId)
        {
            var rule = new LearningRuleSettings { Name = LearningRuleNames.ItemCompleted };
            rule.Values["ItemId"] = model.AfterItemId;

            if (model.AfterMinimumScore is { } minimum)
            {
                rule.Values["MinimumScore"] = minimum.ToString(CultureInfo.InvariantCulture);
            }

            rules.Add(rule);
        }

        if (model.OpensFrom is { } opensFrom)
        {
            var fromUtc = await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(opensFrom, DateTimeKind.Unspecified));
            var rule = new LearningRuleSettings { Name = LearningRuleNames.Date };
            rule.Values["FromUtc"] = fromUtc.ToString("O", CultureInfo.InvariantCulture);
            rules.Add(rule);
        }

        if (model.OpensDaysAfterEnrollment is > 0)
        {
            var rule = new LearningRuleSettings { Name = LearningRuleNames.DaysAfterEnrollment };
            rule.Values["Days"] = model.OpensDaysAfterEnrollment.Value.ToString(CultureInfo.InvariantCulture);
            rules.Add(rule);
        }

        part.ReleaseRules = rules;

        return errors;
    }
}
