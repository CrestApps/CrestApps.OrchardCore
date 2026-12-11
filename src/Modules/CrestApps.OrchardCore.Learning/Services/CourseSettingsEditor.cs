using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// An error of a course editor, by the field of the editor's model it is about.
/// </summary>
/// <param name="Field">The field of the model.</param>
/// <param name="Message">The message.</param>
public sealed record CourseEditorError(string Field, string Message);

/// <summary>
/// Reads and writes a course's settings (its <see cref="CoursePart"/>) as the course editor does, for the editor and the
/// authoring AI tools alike: the checks of every field, the enrollment key kept in its own record, and the rule that only
/// a course manager or an instructor of the course changes the staff, the enrollment mode and the key.
/// </summary>
public sealed class CourseSettingsEditor
{
    private static readonly string[] _staffRoles =
    [
        LearningConstants.CourseStaffRoles.Instructor,
        LearningConstants.CourseStaffRoles.Assistant,
        LearningConstants.CourseStaffRoles.Grader,
        LearningConstants.CourseStaffRoles.Observer,
    ];

    private readonly CourseSettingsPolicy _settingsPolicy;
    private readonly IUserSearchService _userSearchService;
    private readonly LearningSecretStore _keyStore;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CourseSettingsEditor"/> class.
    /// </summary>
    public CourseSettingsEditor(
        CourseSettingsPolicy settingsPolicy,
        IUserSearchService userSearchService,
        LearningSecretStore keyStore,
        ILocalClock localClock,
        IStringLocalizer<CourseSettingsEditor> stringLocalizer)
    {
        _settingsPolicy = settingsPolicy;
        _userSearchService = userSearchService;
        _keyStore = keyStore;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the staff roles of a course the editor sets.
    /// </summary>
    public static IReadOnlyList<string> StaffRoles => _staffRoles;

    /// <summary>
    /// Whether the person may change the staff, the enrollment mode and the key of the course.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="courseId">The course.</param>
    /// <returns><see langword="true"/> when they may.</returns>
    public Task<bool> CanChangeEnrollmentSettingsAsync(ClaimsPrincipal user, string courseId)
        => _settingsPolicy.CanChangeEnrollmentSettingsAsync(user, courseId);

    /// <summary>
    /// Fills the editor's values from the stored course: times in the user's time zone, and whether a key is set, never
    /// the key.
    /// </summary>
    /// <param name="model">The model.</param>
    /// <param name="part">The course's part.</param>
    /// <returns>A task.</returns>
    public async Task FillAsync(CoursePartViewModel model, CoursePart part)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(part);

        var courseId = part.ContentItem.ContentItemId;

        model.CourseId = courseId;
        model.Code = part.Code;
        model.Summary = part.Summary;
        model.Level = part.Level;
        model.EstimatedMinutes = part.EstimatedMinutes;
        model.Starts = await ToLocalAsync(part.StartsUtc);
        model.Ends = await ToLocalAsync(part.EndsUtc);
        model.EnrollmentMode = part.EnrollmentMode;

        // A course that was never saved has no key, even when this request wrote one before another part of the form
        // refused the save: the write is thrown away with the item.
        model.HasEnrollmentKey = part.ContentItem.Id != 0 && await _keyStore.HasAsync(LearningSecretKinds.EnrollmentKey, courseId);
        model.AccessDays = part.AccessDays;
        model.PassMark = part.PassMark;
        model.MinimumGrade = ReadDecimal(part, LearningRuleNames.MinimumGrade, "Grade");
        model.MinimumMinutes = (int?)ReadDecimal(part, LearningRuleNames.MinimumTime, "Minutes");
        model.RequireStaffApproval = part.CompletionCriteria.Any(rule => rule.Name == LearningRuleNames.StaffApproval);
        model.ApprovalRole = CompletionApprovers.RoleOf(part);
        model.NeverCompletes = part.NeverCompletes;
        model.ItemsInOrder = part.ItemsInOrder;
        model.FinalItemId = part.CompletionCriteria.FirstOrDefault(rule => rule.Name == LearningRuleNames.ItemPassed)?.Get("ItemId");
        model.PrerequisiteCourseIds = part.Prerequisites
            .Where(prerequisite => prerequisite.Kind == CompletedCoursePrerequisiteEvaluator.CourseKind)
            .Select(prerequisite => prerequisite.Id)
            .ToArray();
        model.InstructorIds = StaffIds(part, LearningConstants.CourseStaffRoles.Instructor);
        model.AssistantIds = StaffIds(part, LearningConstants.CourseStaffRoles.Assistant);
        model.GraderIds = StaffIds(part, LearningConstants.CourseStaffRoles.Grader);
        model.ObserverIds = StaffIds(part, LearningConstants.CourseStaffRoles.Observer);
        model.GradeCategories = (part.GradeCategories ?? [])
            .Select(category => new GradeCategoryRowViewModel { Id = category.Id, Name = category.Name, Weight = category.Weight, DropLowest = category.DropLowest })
            .ToList();
    }

    /// <summary>
    /// Checks the posted values and writes them to the course's part, as the editor's save does. For a person who may not
    /// change the staff, the enrollment mode and the key, the stored ones stay. The key changes only when there is no
    /// error and <paramref name="mayWriteKey"/> says the rest of the form is valid too.
    /// </summary>
    /// <param name="part">The course's part.</param>
    /// <param name="model">The posted values.</param>
    /// <param name="user">The person saving.</param>
    /// <param name="mayWriteKey">Whether the rest of the save is valid, so the key may be written.</param>
    /// <returns>The errors; none when the values are valid.</returns>
    public async Task<IReadOnlyList<CourseEditorError>> UpdateAsync(CoursePart part, CoursePartViewModel model, ClaimsPrincipal user, Func<bool> mayWriteKey)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(model);

        var errors = new List<CourseEditorError>();

        if (model.PassMark is < 0 or > 100)
        {
            errors.Add(new(nameof(model.PassMark), S["The pass mark is a percentage from 0 to 100."]));
        }

        if (model.MinimumGrade is < 0 or > 100)
        {
            errors.Add(new(nameof(model.MinimumGrade), S["The minimum grade is a percentage from 0 to 100."]));
        }

        var startsUtc = model.Starts is { } starts ? await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(starts, DateTimeKind.Unspecified)) : (DateTime?)null;
        var endsUtc = model.Ends is { } ends ? await _localClock.ToUtcLenientAsync(DateTime.SpecifyKind(ends, DateTimeKind.Unspecified)) : (DateTime?)null;

        if (startsUtc is not null && endsUtc is not null && endsUtc <= startsUtc)
        {
            errors.Add(new(nameof(model.Ends), S["The course must end after it starts."]));
        }

        if (model.AccessDays is < 1)
        {
            errors.Add(new(nameof(model.AccessDays), S["Access is at least one day, or empty for no end."]));
        }

        // The staff, the enrollment mode and the key decide who gets in and who reads learner records, so only a course
        // manager or an instructor of the published course changes them; for anyone else the stored values stay.
        if (!await _settingsPolicy.CanChangeEnrollmentSettingsAsync(user, part.ContentItem.ContentItemId))
        {
            model.EnrollmentMode = part.EnrollmentMode;
            model.NewEnrollmentKey = null;
            model.ClearEnrollmentKey = false;
            model.InstructorIds = StaffIds(part, LearningConstants.CourseStaffRoles.Instructor);
            model.AssistantIds = StaffIds(part, LearningConstants.CourseStaffRoles.Assistant);
            model.GraderIds = StaffIds(part, LearningConstants.CourseStaffRoles.Grader);
            model.ObserverIds = StaffIds(part, LearningConstants.CourseStaffRoles.Observer);
        }
        else
        {
            var posted = (model.InstructorIds ?? []).Concat(model.AssistantIds ?? []).Concat(model.GraderIds ?? []).Concat(model.ObserverIds ?? [])
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            var known = posted.Length == 0
                ? new HashSet<string>(StringComparer.Ordinal)
                : (await _userSearchService.GetAsync(posted)).Select(found => found.UserId).ToHashSet(StringComparer.Ordinal);

            if (posted.Any(id => !known.Contains(id)))
            {
                errors.Add(new(nameof(model.InstructorIds), S["A person chosen for the course staff does not exist."]));
            }
        }

        var keyNeeded = model.EnrollmentMode == EnrollmentMode.Key;
        var hasKey = await _keyStore.HasAsync(LearningSecretKinds.EnrollmentKey, part.ContentItem.ContentItemId) && !model.ClearEnrollmentKey;

        if (keyNeeded && !hasKey && string.IsNullOrWhiteSpace(model.NewEnrollmentKey))
        {
            errors.Add(new(nameof(model.NewEnrollmentKey), S["A course that needs an enrollment key needs a key."]));
        }

        if (!string.IsNullOrWhiteSpace(model.NewEnrollmentKey) && model.NewEnrollmentKey.Trim().Length < 6)
        {
            errors.Add(new(nameof(model.NewEnrollmentKey), S["An enrollment key has at least 6 characters."]));
        }

        part.Code = model.Code?.Trim();
        part.Summary = model.Summary?.Trim();
        part.Level = model.Level?.Trim();
        part.EstimatedMinutes = model.EstimatedMinutes is > 0 ? model.EstimatedMinutes : null;
        part.StartsUtc = startsUtc is { } startUtc ? DateTime.SpecifyKind(startUtc, DateTimeKind.Utc) : null;
        part.EndsUtc = endsUtc is { } endUtc ? DateTime.SpecifyKind(endUtc, DateTimeKind.Utc) : null;
        part.EnrollmentMode = model.EnrollmentMode;
        part.AccessDays = model.AccessDays;
        part.PassMark = model.PassMark;
        part.GradeCategories = ReadGradeCategories(part, model, errors);

        // The key is kept in its own record, out of the content item; it changes only when the rest of the form is valid.
        if (errors.Count == 0 && (mayWriteKey?.Invoke() ?? true))
        {
            if (!string.IsNullOrWhiteSpace(model.NewEnrollmentKey))
            {
                await _keyStore.SetAsync(LearningSecretKinds.EnrollmentKey, part.ContentItem.ContentItemId, model.NewEnrollmentKey);
            }
            else if (model.ClearEnrollmentKey)
            {
                await _keyStore.SetHashAsync(LearningSecretKinds.EnrollmentKey, part.ContentItem.ContentItemId, null);
            }
        }

        var criteria = part.CompletionCriteria
            .Where(rule => rule.Name is not (LearningRuleNames.MinimumGrade or LearningRuleNames.MinimumTime or LearningRuleNames.StaffApproval or LearningRuleNames.ItemPassed))
            .ToList();

        if (model.MinimumGrade is { } grade)
        {
            criteria.Add(Rule(LearningRuleNames.MinimumGrade, "Grade", grade.ToString(CultureInfo.InvariantCulture)));
        }

        if (model.MinimumMinutes is > 0)
        {
            criteria.Add(Rule(LearningRuleNames.MinimumTime, "Minutes", model.MinimumMinutes.Value.ToString(CultureInfo.InvariantCulture)));
        }

        if (model.RequireStaffApproval)
        {
            var approval = new LearningRuleSettings { Name = LearningRuleNames.StaffApproval };

            if (!string.IsNullOrWhiteSpace(model.ApprovalRole))
            {
                approval.Values["Role"] = model.ApprovalRole.Trim();
            }

            criteria.Add(approval);
        }

        part.NeverCompletes = model.NeverCompletes;
        part.ItemsInOrder = model.ItemsInOrder;

        if (!string.IsNullOrEmpty(model.FinalItemId))
        {
            criteria.Add(Rule(LearningRuleNames.ItemPassed, "ItemId", model.FinalItemId));
        }

        part.CompletionCriteria = criteria;
        part.Prerequisites = part.Prerequisites
            .Where(prerequisite => prerequisite.Kind != CompletedCoursePrerequisiteEvaluator.CourseKind)
            .Concat((model.PrerequisiteCourseIds ?? [])
                .Where(id => !string.IsNullOrEmpty(id) && id != part.ContentItem.ContentItemId)
                .Distinct(StringComparer.Ordinal)
                .Select(id => new CoursePrerequisite { Kind = CompletedCoursePrerequisiteEvaluator.CourseKind, Id = id }))
            .ToList();
        part.Staff = part.Staff
            .Where(staff => !_staffRoles.Contains(staff.Role))
            .Concat(Staff(model.InstructorIds, LearningConstants.CourseStaffRoles.Instructor))
            .Concat(Staff(model.AssistantIds, LearningConstants.CourseStaffRoles.Assistant))
            .Concat(Staff(model.GraderIds, LearningConstants.CourseStaffRoles.Grader))
            .Concat(Staff(model.ObserverIds, LearningConstants.CourseStaffRoles.Observer))
            .ToList();

        return errors;
    }

    /// <summary>
    /// Gets the user ids of a course's staff in one role.
    /// </summary>
    /// <param name="part">The course's part.</param>
    /// <param name="role">The role.</param>
    /// <returns>The user ids.</returns>
    public static string[] StaffIds(CoursePart part, string role)
        => (part?.Staff ?? []).Where(staff => staff.Role == role && !string.IsNullOrEmpty(staff.UserId)).Select(staff => staff.UserId).ToArray();

    private List<GradeCategory> ReadGradeCategories(CoursePart part, CoursePartViewModel model, List<CourseEditorError> errors)
    {
        var existing = (part.GradeCategories ?? [])
            .Where(category => !string.IsNullOrEmpty(category?.Id))
            .Select(category => category.Id)
            .ToHashSet(StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var categories = new List<GradeCategory>();

        foreach (var row in model.GradeCategories ?? [])
        {
            if (string.IsNullOrWhiteSpace(row?.Name))
            {
                continue;
            }

            var name = row.Name.Trim();

            if (row.Weight is not > 0)
            {
                errors.Add(new(nameof(model.GradeCategories), S["The weight of the category '{0}' must be more than zero.", name]));
            }

            if (row.DropLowest is < 0)
            {
                errors.Add(new(nameof(model.GradeCategories), S["The category '{0}' cannot drop fewer than zero scores.", name]));
            }

            var id = row.Id?.Trim();

            if (string.IsNullOrEmpty(id) || !existing.Contains(id) || !used.Add(id))
            {
                id = IdGenerator.GenerateId();
                used.Add(id);
            }

            categories.Add(new GradeCategory
            {
                Id = id,
                Name = name,
                Weight = row.Weight is > 0 ? row.Weight.Value : 1,
                DropLowest = row.DropLowest is > 0 ? row.DropLowest.Value : 0,
            });
        }

        if (categories.GroupBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase).Any(group => group.Count() > 1))
        {
            errors.Add(new(nameof(model.GradeCategories), S["Give each grade category a different name."]));
        }

        return categories;
    }

    private async Task<DateTime?> ToLocalAsync(DateTime? utc)
        => utc is { } value ? (await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)))).DateTime : null;

    private static decimal? ReadDecimal(CoursePart part, string ruleName, string key)
    {
        var value = part.CompletionCriteria.FirstOrDefault(rule => rule.Name == ruleName)?.Get(key);

        return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    private static LearningRuleSettings Rule(string name, string key, string value)
    {
        var rule = new LearningRuleSettings { Name = name };
        rule.Values[key] = value;

        return rule;
    }

    private static IEnumerable<CourseStaffMember> Staff(IEnumerable<string> userIds, string role)
        => (userIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .Select(id => new CourseStaffMember { UserId = id, Role = role });
}
