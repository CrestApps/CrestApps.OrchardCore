using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Learning.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.AITools;

/// <summary>
/// The base of the course authoring tools. A course or a course item is changed by someone who may edit it
/// (<see cref="CommonPermissions.EditContent"/> on the item, which course staff hold for their own courses), through the
/// editors' services, and saved as the content editor saves (<see cref="CourseContentSaver"/>).
/// </summary>
internal abstract class CourseAuthoringToolBase : LearningToolBase
{
    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <summary>
    /// Loads the latest version of a course the caller may edit.
    /// </summary>
    protected static async Task<(ContentItem Course, string Refusal)> LoadCourseAsync(IServiceProvider services, ClaimsPrincipal user, string courseId, string nothing)
    {
        var course = string.IsNullOrEmpty(courseId) ? null : await services.GetRequiredService<IContentManager>().GetAsync(courseId, VersionOptions.Latest);

        if (course is null || !course.Has<CoursePart>())
        {
            return (null, $"Nothing was {nothing}: '{courseId}' is not a course. findCourses gives the ids.");
        }

        if (!await IsAllowedAsync(services, user, CommonPermissions.EditContent, course))
        {
            return (null, $"Nothing was {nothing}: the user may not edit this course. It needs 'EditContent' on it, which course staff hold for their own courses.");
        }

        return (course, null);
    }

    /// <summary>
    /// Says how a save ended.
    /// </summary>
    protected static string Outcome(CourseSaveResult result)
        => result.Published
            ? "The change is published."
            : result.Item?.Published == false
                ? "The change is saved in a draft: publish it from the editor to take effect (the course had unpublished changes, the change was asked for as a draft, or the user may not publish)."
                : "The change is saved.";

    /// <summary>
    /// Reads a local date and time argument ("yyyy-MM-dd" or "yyyy-MM-ddTHH:mm") as the editor's date fields hold it.
    /// </summary>
    protected static (bool Given, bool Valid, DateTime? Local) ReadLocal(AIFunctionArguments arguments, string name)
    {
        var text = Read(arguments, name);

        if (text is null)
        {
            return (false, true, null);
        }

        return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)
            ? (true, true, DateTime.SpecifyKind(local, DateTimeKind.Unspecified))
            : (true, false, null);
    }

    /// <summary>
    /// Whether the "clear" argument names a field.
    /// </summary>
    protected static bool Clears(AIFunctionArguments arguments, string field)
        => ReadList(arguments, "clear")?.Contains(field, StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Writes a local editor time as "yyyy-MM-dd HH:mm".
    /// </summary>
    protected static string Format(DateTime? local)
        => local?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}

/// <summary>
/// Finds courses by title or code, only among the courses the caller may manage (Manage courses) or teach (an instructor,
/// assistant or grader with Manage the courses you teach).
/// </summary>
internal sealed class FindCoursesTool : CourseAuthoringToolBase
{
    public const string TheName = "findCourses";

    private static readonly string[] _teachingRoles = [LearningConstants.CourseStaffRoles.Instructor, LearningConstants.CourseStaffRoles.Assistant, LearningConstants.CourseStaffRoles.Grader];

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Finds courses by words in the title or by code, among the courses the user may manage or teaches, with their id, code, whether they are published or have a draft, and the enrollment mode.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "text": { "type": "string", "description": "Optional. Words in the title, or the course code." },
            "take": { "type": "integer", "description": "Optional. 1 to 50; 20 by default." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        IReadOnlyCollection<string> scope = null;

        if (!await IsAllowedAsync(services, user, LearningPermissions.ManageCourses))
        {
            if (!await IsAllowedAsync(services, user, LearningPermissions.ManageOwnCourses))
            {
                return Denied(LearningPermissions.ManageOwnCourses);
            }

            scope = await services.GetRequiredService<ICourseStructureService>().GetStaffCourseIdsAsync(UserIdOf(user), _teachingRoles);
        }

        var text = Read(arguments, "text");
        var take = Math.Clamp(ReadInt(arguments, "take") ?? 20, 1, 50);
        var lookup = services.GetRequiredService<CourseLookup>();
        var found = (await lookup.SearchCoursesAsync(text, 200, cancellationToken)).ToList();

        if (text is not null)
        {
            // A code is matched whole, as people type it.
            found.AddRange((await lookup.ListCoursesAsync(500, cancellationToken))
                .Where(course => course.TryGet<CoursePart>(out var part) && string.Equals(part.Code?.Trim(), text, StringComparison.OrdinalIgnoreCase)));
        }

        var courses = found
            .DistinctBy(course => course.ContentItemId)
            .Where(course => scope is null || scope.Contains(course.ContentItemId))
            .ToList();

        return Json(new
        {
            total = courses.Count,
            truncated = courses.Count > take,
            courses = courses.Take(take).Select(course => new
            {
                id = course.ContentItemId,
                title = course.DisplayText,
                code = course.TryGet<CoursePart>(out var part) ? part.Code : null,
                published = course.Published,
                hasDraft = !course.Published,
                enrollmentMode = part?.EnrollmentMode.ToString(),
            }),
        });
    }
}

/// <summary>
/// Reads a course in one call, as its editor shows it: settings, enrollment, dates, pass mark and completion, staff,
/// prerequisites, the outline with every item the course holds, and the enrollment counts.
/// </summary>
internal sealed class GetCourseTool : CourseAuthoringToolBase
{
    public const string TheName = "getCourse";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Reads a course: code, summary, level, dates, enrollment mode (and whether a key is set, never the key), access days, pass mark and completion criteria, prerequisites, grade categories, staff by role, whether the user may change the enrollment mode and staff, the outline sections with their items (title, type, required, published) and the items not placed yet, and the enrollment counts by status.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseId": { "type": "string", "description": "The course's id (findCourses returns it)." }
          },
          "required": ["courseId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (course, refusal) = await LoadCourseAsync(services, user, Read(arguments, "courseId"), "found");

        if (refusal is not null)
        {
            return refusal;
        }

        var settingsEditor = services.GetRequiredService<CourseSettingsEditor>();
        var part = course.Get<CoursePart>(nameof(CoursePart));
        var settings = new CoursePartViewModel();

        await settingsEditor.FillAsync(settings, part);

        var outline = new CourseOutlinePartViewModel();

        if (course.TryGet<CourseOutlinePart>(out var outlinePart))
        {
            await services.GetRequiredService<CourseOutlineEditor>().FillAsync(outline, outlinePart, isNew: false);
        }

        var names = await NamesAsync(services, part.Staff.Select(staff => staff.UserId), cancellationToken);
        var contentManager = services.GetRequiredService<IContentManager>();
        var prerequisites = new List<object>();

        foreach (var id in settings.PrerequisiteCourseIds)
        {
            prerequisites.Add(new { id, title = (await contentManager.GetAsync(id, VersionOptions.Latest))?.DisplayText ?? id });
        }

        var store = services.GetRequiredService<IEnrollmentStore>();
        var counts = new Dictionary<string, int>();

        foreach (var status in Enum.GetValues<EnrollmentStatus>())
        {
            var (count, _) = await store.PageAsync(new EnrollmentQuery { CourseId = course.ContentItemId, Status = status }, 1, 1, cancellationToken);
            counts[status.ToString()] = count;
        }

        return Json(new
        {
            id = course.ContentItemId,
            title = course.DisplayText,
            published = course.Published,
            hasDraft = !course.Published,
            timeZone = await TimeZoneAsync(services),
            code = settings.Code,
            summary = settings.Summary,
            level = settings.Level,
            estimatedMinutes = settings.EstimatedMinutes,
            starts = Format(settings.Starts),
            ends = Format(settings.Ends),
            enrollmentMode = settings.EnrollmentMode.ToString(),
            hasEnrollmentKey = settings.HasEnrollmentKey,
            accessDays = settings.AccessDays,
            passMark = settings.PassMark,
            minimumGrade = settings.MinimumGrade,
            minimumMinutes = settings.MinimumMinutes,
            requireStaffApproval = settings.RequireStaffApproval,
            approvalRole = settings.ApprovalRole,
            neverCompletes = settings.NeverCompletes,
            itemsInOrder = settings.ItemsInOrder,
            finalItemId = settings.FinalItemId,
            prerequisites,
            gradeCategories = settings.GradeCategories.Select(category => new { id = category.Id, name = category.Name, weight = category.Weight, dropLowest = category.DropLowest }),
            staff = part.Staff.Select(staff => new { role = staff.Role, person = names.TryGetValue(staff.UserId ?? string.Empty, out var name) ? name : staff.UserId, userId = staff.UserId }),
            canChangeEnrollmentSettings = await settingsEditor.CanChangeEnrollmentSettingsAsync(user, course.ContentItemId),
            sections = outline.Sections.Select(section => new
            {
                id = section.Id,
                title = section.Title,
                summary = section.Summary,
                opensDaysAfterEnrollment = section.OpensDaysAfterEnrollment,
                items = outline.Items.Where(item => item.SectionId == section.Id).Select(Item),
            }),
            unplacedItems = outline.Items.Where(item => item.SectionId is null).Select(Item),
            enrollments = counts,
        });
    }

    private static object Item(CourseOutlineItemViewModel item)
        => new { itemId = item.ContentItemId, title = item.Title, type = item.TypeDisplayName, required = item.Required, published = item.Published };
}

/// <summary>
/// Changes a course's settings as the course editor does, with its checks. The enrollment mode only changes for someone
/// who may (a course manager or an instructor of the course): for anyone else it is refused plainly, never put back
/// without a word. The enrollment key is never taken here; it is typed in the course editor.
/// </summary>
internal sealed class SaveCourseSettingsTool : CourseAuthoringToolBase
{
    public const string TheName = "saveCourseSettings";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Changes a course's settings with the course editor's checks: code, summary, level, estimated minutes, start and end, enrollment mode, access days, pass mark, minimum grade and time, staff approval, never completes, items in order, final assessment, prerequisites and grade categories. Only what is given changes; 'clear' empties fields. The enrollment key is never taken: it is typed in the course editor. Staff are set with setCourseStaff.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseId": { "type": "string", "description": "The course's id." },
            "code": { "type": "string" },
            "summary": { "type": "string" },
            "level": { "type": "string" },
            "estimatedMinutes": { "type": "integer" },
            "starts": { "type": "string", "description": "When the course starts, 'yyyy-MM-ddTHH:mm' in the user's time zone." },
            "ends": { "type": "string", "description": "When the course ends, 'yyyy-MM-ddTHH:mm' in the user's time zone." },
            "enrollmentMode": { "type": "string", "enum": ["Closed", "Open", "Key", "Approval"], "description": "Closed: staff enroll; Open: learners enroll at once; Key: with the enrollment key; Approval: learners ask and wait." },
            "accessDays": { "type": "integer", "description": "Days of access after enrolling." },
            "passMark": { "type": "number", "description": "Percent, 0 to 100." },
            "minimumGrade": { "type": "number", "description": "The course grade needed to complete, percent." },
            "minimumMinutes": { "type": "integer", "description": "Time on the course needed to complete." },
            "requireStaffApproval": { "type": "boolean" },
            "approvalRole": { "type": "string", "description": "Who approves: Instructor, Assistant, Grader or Observer; empty for anyone who manages enrollments." },
            "neverCompletes": { "type": "boolean" },
            "itemsInOrder": { "type": "boolean" },
            "finalItemId": { "type": "string", "description": "A course item the learner must pass to complete." },
            "prerequisiteCourseIds": { "type": "array", "items": { "type": "string" }, "description": "Courses to complete first; replaces the list." },
            "gradeCategories": { "type": "array", "items": { "type": "object", "properties": { "id": { "type": "string" }, "name": { "type": "string" }, "weight": { "type": "number" }, "dropLowest": { "type": "integer" } } }, "description": "Replaces the grade categories; keep an id to keep a category." },
            "clear": { "type": "array", "items": { "type": "string" }, "description": "Fields to empty: code, summary, level, estimatedMinutes, starts, ends, accessDays, passMark, minimumGrade, minimumMinutes, approvalRole, finalItemId." },
            "saveAsDraft": { "type": "boolean", "description": "Optional. Keep the change in a draft instead of publishing it." }
          },
          "required": ["courseId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (course, refusal) = await LoadCourseAsync(services, user, Read(arguments, "courseId"), "saved");

        if (refusal is not null)
        {
            return refusal;
        }

        var editor = services.GetRequiredService<CourseSettingsEditor>();
        var model = new CoursePartViewModel();

        await editor.FillAsync(model, course.Get<CoursePart>(nameof(CoursePart)));

        var starts = ReadLocal(arguments, "starts");
        var ends = ReadLocal(arguments, "ends");

        if (!starts.Valid || !ends.Valid)
        {
            return "Nothing was saved: write the dates as 'yyyy-MM-dd' or 'yyyy-MM-ddTHH:mm'.";
        }

        if (Read(arguments, "enrollmentMode") is { } modeText)
        {
            if (!Enum.TryParse<EnrollmentMode>(modeText, ignoreCase: true, out var mode))
            {
                return $"Nothing was saved: '{modeText}' is not an enrollment mode. Use Closed, Open, Key or Approval.";
            }

            if (mode != model.EnrollmentMode && !await editor.CanChangeEnrollmentSettingsAsync(user, course.ContentItemId))
            {
                return "Nothing was saved: the user may not change the enrollment mode of this course. Only someone with Manage courses, or an instructor of the course with Manage the courses you teach, may change it.";
            }

            if (mode == EnrollmentMode.Key && !model.HasEnrollmentKey)
            {
                return "Nothing was saved: a course that needs an enrollment key needs a key, and the key is never sent in the chat. Set the mode and type the key in the course editor.";
            }

            model.EnrollmentMode = mode;
        }

        model.Code = Clears(arguments, "code") ? null : Read(arguments, "code") ?? model.Code;
        model.Summary = Clears(arguments, "summary") ? null : Read(arguments, "summary") ?? model.Summary;
        model.Level = Clears(arguments, "level") ? null : Read(arguments, "level") ?? model.Level;
        model.EstimatedMinutes = Clears(arguments, "estimatedMinutes") ? null : ReadInt(arguments, "estimatedMinutes") ?? model.EstimatedMinutes;
        model.Starts = Clears(arguments, "starts") ? null : starts.Local ?? model.Starts;
        model.Ends = Clears(arguments, "ends") ? null : ends.Local ?? model.Ends;
        model.AccessDays = Clears(arguments, "accessDays") ? null : ReadInt(arguments, "accessDays") ?? model.AccessDays;
        model.PassMark = Clears(arguments, "passMark") ? null : ReadDecimal(arguments, "passMark") ?? model.PassMark;
        model.MinimumGrade = Clears(arguments, "minimumGrade") ? null : ReadDecimal(arguments, "minimumGrade") ?? model.MinimumGrade;
        model.MinimumMinutes = Clears(arguments, "minimumMinutes") ? null : ReadInt(arguments, "minimumMinutes") ?? model.MinimumMinutes;
        model.RequireStaffApproval = ReadBool(arguments, "requireStaffApproval") ?? model.RequireStaffApproval;
        model.ApprovalRole = Clears(arguments, "approvalRole") ? null : Read(arguments, "approvalRole") ?? model.ApprovalRole;
        model.NeverCompletes = ReadBool(arguments, "neverCompletes") ?? model.NeverCompletes;
        model.ItemsInOrder = ReadBool(arguments, "itemsInOrder") ?? model.ItemsInOrder;
        model.FinalItemId = Clears(arguments, "finalItemId") ? null : Read(arguments, "finalItemId") ?? model.FinalItemId;

        if (ReadList(arguments, "prerequisiteCourseIds") is { } prerequisites)
        {
            model.PrerequisiteCourseIds = [.. prerequisites];
        }

        if (ReadObjects(arguments, "gradeCategories") is { } categories)
        {
            model.GradeCategories = categories.Select(category => new GradeCategoryRowViewModel
            {
                Id = Text(category, "id"),
                Name = Text(category, "name"),
                Weight = decimal.TryParse(Text(category, "weight"), NumberStyles.Number, CultureInfo.InvariantCulture, out var weight) ? weight : 1,
                DropLowest = int.TryParse(Text(category, "dropLowest"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var drop) ? drop : 0,
            }).ToList();
        }

        var result = await services.GetRequiredService<CourseContentSaver>().SaveAsync(user, course, ReadBool(arguments, "saveAsDraft") == true, async item =>
        {
            var part = item.Get<CoursePart>(nameof(CoursePart));
            var errors = await editor.UpdateAsync(part, model, user, () => true);

            part.Apply();

            return errors.Select(error => error.Message).ToArray();
        });

        if (!result.Succeeded)
        {
            return "Nothing was saved: " + string.Join(" ", result.Errors);
        }

        var saved = new CoursePartViewModel();

        await editor.FillAsync(saved, result.Item.Get<CoursePart>(nameof(CoursePart)));

        return Json(new
        {
            message = Outcome(result),
            id = result.Item.ContentItemId,
            enrollmentMode = saved.EnrollmentMode.ToString(),
            starts = Format(saved.Starts),
            ends = Format(saved.Ends),
            passMark = saved.PassMark,
            minimumGrade = saved.MinimumGrade,
            requireStaffApproval = saved.RequireStaffApproval,
        });
    }
}

/// <summary>
/// Sets a course's instructors, assistants, graders and observers, as the Staff fields of the course editor do. Only a
/// course manager or an instructor of the course may: anyone else is refused plainly (Fix first #4).
/// </summary>
internal sealed class SetCourseStaffTool : CourseAuthoringToolBase
{
    public const string TheName = "setCourseStaff";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Sets a course's instructors, assistants, graders and observers. Each role given replaces that role's people (an empty list removes them all); a role left out is unchanged. Only someone with Manage courses, or an instructor of the course, may change the staff.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseId": { "type": "string", "description": "The course's id." },
            "instructors": { "type": "array", "items": { "type": "string" }, "description": "User names, e-mails or user ids." },
            "assistants": { "type": "array", "items": { "type": "string" } },
            "graders": { "type": "array", "items": { "type": "string" } },
            "observers": { "type": "array", "items": { "type": "string" } },
            "saveAsDraft": { "type": "boolean", "description": "Optional. Keep the change in a draft instead of publishing it." }
          },
          "required": ["courseId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (course, refusal) = await LoadCourseAsync(services, user, Read(arguments, "courseId"), "changed");

        if (refusal is not null)
        {
            return refusal;
        }

        var editor = services.GetRequiredService<CourseSettingsEditor>();

        if (!await editor.CanChangeEnrollmentSettingsAsync(user, course.ContentItemId))
        {
            return "Nothing was changed: the user may not change the staff of this course. Only someone with Manage courses, or an instructor of the course with Manage the courses you teach, may change it.";
        }

        var model = new CoursePartViewModel();

        await editor.FillAsync(model, course.Get<CoursePart>(nameof(CoursePart)));

        var unknown = new List<string>();
        var given = false;

        foreach (var (argument, set) in new (string, Action<string[]>)[]
        {
            ("instructors", ids => model.InstructorIds = ids),
            ("assistants", ids => model.AssistantIds = ids),
            ("graders", ids => model.GraderIds = ids),
            ("observers", ids => model.ObserverIds = ids),
        })
        {
            if (ReadList(arguments, argument) is not { } people)
            {
                continue;
            }

            given = true;
            var ids = new List<string>();

            foreach (var person in people)
            {
                var found = await FindPersonAsync(services, person, cancellationToken);

                if (found is null)
                {
                    unknown.Add(person);
                }
                else
                {
                    ids.Add(found.UserId);
                }
            }

            set([.. ids]);
        }

        if (!given)
        {
            return "Nothing was changed: give the instructors, assistants, graders or observers.";
        }

        if (unknown.Count > 0)
        {
            return $"Nothing was changed: no single person has the user name, e-mail or id {string.Join(", ", unknown.Select(person => $"'{person}'"))}.";
        }

        var result = await services.GetRequiredService<CourseContentSaver>().SaveAsync(user, course, ReadBool(arguments, "saveAsDraft") == true, async item =>
        {
            var part = item.Get<CoursePart>(nameof(CoursePart));
            var errors = await editor.UpdateAsync(part, model, user, () => true);

            part.Apply();

            return errors.Select(error => error.Message).ToArray();
        });

        if (!result.Succeeded)
        {
            return "Nothing was changed: " + string.Join(" ", result.Errors);
        }

        var staff = result.Item.Get<CoursePart>(nameof(CoursePart)).Staff;
        var names = await NamesAsync(services, staff.Select(member => member.UserId), cancellationToken);

        return Json(new
        {
            message = Outcome(result),
            staff = staff.Select(member => new { role = member.Role, person = names.TryGetValue(member.UserId ?? string.Empty, out var name) ? name : member.UserId }),
        });
    }
}

/// <summary>
/// Arranges a course's outline as the Outline card of the course editor does: its sections (title, summary, opens days
/// after enrollment) and the order of the course's items in them, each required or not.
/// </summary>
internal sealed class SaveCourseOutlineTool : CourseAuthoringToolBase
{
    public const string TheName = "saveCourseOutline";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Arranges a course: its sections in order (title, summary, opens a number of days after enrollment) and, in each, the course's items in order, each required or not. The sections replace the outline; keep a section's id to keep its other release rules. An item left out of every section stays in the course, unplaced. Items are added to a course in its editor; this only arranges them.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseId": { "type": "string", "description": "The course's id." },
            "sections": {
              "type": "array",
              "description": "The sections in order.",
              "items": {
                "type": "object",
                "properties": {
                  "id": { "type": "string", "description": "Optional. A section's id from getCourse, to keep it." },
                  "title": { "type": "string" },
                  "summary": { "type": "string" },
                  "opensDaysAfterEnrollment": { "type": "integer" },
                  "items": { "type": "array", "items": { "type": "object", "properties": { "itemId": { "type": "string" }, "required": { "type": "boolean" } }, "required": ["itemId"] } }
                },
                "required": ["title"]
              }
            },
            "saveAsDraft": { "type": "boolean", "description": "Optional. Keep the change in a draft instead of publishing it." }
          },
          "required": ["courseId", "sections"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (course, refusal) = await LoadCourseAsync(services, user, Read(arguments, "courseId"), "changed");

        if (refusal is not null)
        {
            return refusal;
        }

        var sections = ReadObjects(arguments, "sections");

        if (sections is null || sections.Count == 0 || sections.Any(section => Text(section, "title") is null))
        {
            return "Nothing was changed: give the sections in order, each with a title.";
        }

        var contained = (await services.GetRequiredService<CourseEditorOptions>().GetContainedItemsAsync(course.ContentItemId))
            .Select(item => item.ContentItemId)
            .ToHashSet(StringComparer.Ordinal);
        var model = new CourseOutlinePartViewModel();
        var unknown = new List<string>();
        var order = 0;
        var position = 0;

        foreach (var section in sections)
        {
            var id = Text(section, "id") ?? global::OrchardCore.IdGenerator.GenerateId();

            model.Sections.Add(new CourseOutlineSectionViewModel
            {
                Id = id,
                Title = Text(section, "title"),
                Summary = Text(section, "summary"),
                Order = ++order,
                OpensDaysAfterEnrollment = int.TryParse(Text(section, "opensDaysAfterEnrollment"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) ? days : null,
            });

            if (section.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    var itemId = Text(item, "itemId");

                    if (itemId is null)
                    {
                        continue;
                    }

                    if (!contained.Contains(itemId))
                    {
                        unknown.Add(itemId);

                        continue;
                    }

                    model.Items.Add(new CourseOutlineItemViewModel
                    {
                        ContentItemId = itemId,
                        SectionId = id,
                        Order = ++position,
                        Required = !bool.TryParse(Text(item, "required"), out var required) || required,
                    });
                }
            }
        }

        if (unknown.Count > 0)
        {
            return $"Nothing was changed: these are not items of the course: {string.Join(", ", unknown)}. getCourse lists them.";
        }

        var result = await services.GetRequiredService<CourseContentSaver>().SaveAsync(user, course, ReadBool(arguments, "saveAsDraft") == true, item =>
        {
            var part = item.GetOrCreate<CourseOutlinePart>();

            CourseOutlineEditor.Apply(part, model);
            part.Apply();

            return Task.FromResult<IReadOnlyList<string>>([]);
        });

        if (!result.Succeeded)
        {
            return "Nothing was changed: " + string.Join(" ", result.Errors);
        }

        var saved = result.Item.Get<CourseOutlinePart>(nameof(CourseOutlinePart));

        return Json(new
        {
            message = Outcome(result),
            sections = saved.Sections.Select(section => new
            {
                id = section.Id,
                title = section.Title,
                opensDaysAfterEnrollment = CourseOutlineEditor.DaysAfterEnrollment(section),
                items = section.Items.Select(item => new { itemId = item.ContentItemId, required = item.Required }),
            }),
        });
    }
}

/// <summary>
/// Changes a course item's settings as the Course item card of its editor does, with its checks: how it completes,
/// time, grading, pass mark, gradebook category, free preview, self-reported results and when it opens.
/// </summary>
internal sealed class SaveCourseItemSettingsTool : CourseAuthoringToolBase
{
    public const string TheName = "saveCourseItemSettings";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Changes a course item's settings with the item editor's checks: how it completes (only the modes its kind allows), minimum and estimated minutes, gradable and weight, pass mark, grade category, free preview, self-reported results, and when it opens (after another item with a minimum score, from a date, days after enrollment, or only for some people or an audience). Only what is given changes; 'clear' empties fields.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "itemId": { "type": "string", "description": "The course item's id (getCourse lists them)." },
            "completionMode": { "type": "string", "description": "Viewed, MarkedDone, MinimumTime, Watched, Acknowledged, Submitted, Graded, Passed, Attended, PackageReported or MinimumScore, as the item's kind allows." },
            "minimumMinutes": { "type": "integer" },
            "estimatedMinutes": { "type": "integer" },
            "gradable": { "type": "boolean" },
            "weight": { "type": "number" },
            "passMark": { "type": "number", "description": "Percent, 0 to 100." },
            "gradeCategoryId": { "type": "string", "description": "A grade category of the course (getCourse lists them)." },
            "freePreview": { "type": "boolean" },
            "allowSelfReported": { "type": "boolean" },
            "afterItemId": { "type": "string", "description": "Opens once this item of the course is completed." },
            "afterMinimumScore": { "type": "number", "description": "With afterItemId: the score needed, percent." },
            "opensFrom": { "type": "string", "description": "Opens from this time, 'yyyy-MM-ddTHH:mm' in the user's time zone." },
            "opensDaysAfterEnrollment": { "type": "integer" },
            "restrictedPeople": { "type": "array", "items": { "type": "string" }, "description": "Only these people (user names, e-mails or ids) may open it." },
            "restrictedAudience": { "type": "string", "description": "Only this audience may open it." },
            "clear": { "type": "array", "items": { "type": "string" }, "description": "Fields to empty: minimumMinutes, estimatedMinutes, passMark, gradeCategoryId, afterItemId, afterMinimumScore, opensFrom, opensDaysAfterEnrollment, restrictedPeople, restrictedAudience." },
            "saveAsDraft": { "type": "boolean", "description": "Optional. Keep the change in a draft instead of publishing it." }
          },
          "required": ["itemId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var itemId = Read(arguments, "itemId");
        var latest = itemId is null ? null : await services.GetRequiredService<IContentManager>().GetAsync(itemId, VersionOptions.Latest);

        if (latest is null || !latest.TryGet<CourseItemPart>(out var stored))
        {
            return $"Nothing was saved: '{itemId}' is not a course item. getCourse lists them.";
        }

        if (!await IsAllowedAsync(services, user, CommonPermissions.EditContent, latest))
        {
            return "Nothing was saved: the user may not edit this course item. It needs 'EditContent' on it.";
        }

        var definition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(latest.ContentType);
        var settings = definition?.Parts.FirstOrDefault(part => part.PartDefinition?.Name == nameof(CourseItemPart))?.GetSettings<CourseItemPartSettings>() ?? new CourseItemPartSettings();
        var editor = services.GetRequiredService<CourseItemSettingsEditor>();
        var model = new CourseItemPartViewModel();

        await editor.FillAsync(model, stored, settings);

        var opensFrom = ReadLocal(arguments, "opensFrom");

        if (!opensFrom.Valid)
        {
            return "Nothing was saved: write opensFrom as 'yyyy-MM-dd' or 'yyyy-MM-ddTHH:mm'.";
        }

        var restricted = new List<string>();

        foreach (var person in ReadList(arguments, "restrictedPeople") ?? [])
        {
            var found = await FindPersonAsync(services, person, cancellationToken);

            if (found is null)
            {
                return $"Nothing was saved: no single person has the user name, e-mail or id '{person}'.";
            }

            restricted.Add(found.UserId);
        }

        model.CompletionMode = Read(arguments, "completionMode") ?? model.CompletionMode;
        model.MinimumMinutes = Clears(arguments, "minimumMinutes") ? null : ReadInt(arguments, "minimumMinutes") ?? model.MinimumMinutes;
        model.EstimatedMinutes = Clears(arguments, "estimatedMinutes") ? null : ReadInt(arguments, "estimatedMinutes") ?? model.EstimatedMinutes;
        model.Gradable = ReadBool(arguments, "gradable") ?? model.Gradable;
        model.Weight = ReadDecimal(arguments, "weight") ?? model.Weight;
        model.PassMark = Clears(arguments, "passMark") ? null : ReadDecimal(arguments, "passMark") ?? model.PassMark;
        model.GradeCategoryId = Clears(arguments, "gradeCategoryId") ? null : Read(arguments, "gradeCategoryId") ?? model.GradeCategoryId;
        model.FreePreview = ReadBool(arguments, "freePreview") ?? model.FreePreview;
        model.AllowSelfReported = ReadBool(arguments, "allowSelfReported") ?? model.AllowSelfReported;
        model.AfterItemId = Clears(arguments, "afterItemId") ? null : Read(arguments, "afterItemId") ?? model.AfterItemId;
        model.AfterMinimumScore = Clears(arguments, "afterMinimumScore") ? null : ReadDecimal(arguments, "afterMinimumScore") ?? model.AfterMinimumScore;
        model.OpensFrom = Clears(arguments, "opensFrom") ? null : opensFrom.Local ?? model.OpensFrom;
        model.OpensDaysAfterEnrollment = Clears(arguments, "opensDaysAfterEnrollment") ? null : ReadInt(arguments, "opensDaysAfterEnrollment") ?? model.OpensDaysAfterEnrollment;
        model.RestrictedUserIds = Clears(arguments, "restrictedPeople") ? [] : restricted.Count > 0 ? [.. restricted] : model.RestrictedUserIds;
        model.RestrictedAudience = Clears(arguments, "restrictedAudience") ? null : Read(arguments, "restrictedAudience") ?? model.RestrictedAudience;

        var result = await services.GetRequiredService<CourseContentSaver>().SaveAsync(user, latest, ReadBool(arguments, "saveAsDraft") == true, async item =>
        {
            var part = item.Get<CourseItemPart>(nameof(CourseItemPart));
            var errors = await editor.UpdateAsync(part, model, settings);

            part.Apply();

            return errors.Select(error => error.Message).ToArray();
        });

        if (!result.Succeeded)
        {
            var modes = editor.FindKind(stored, settings)?.CompletionModes;

            return "Nothing was saved: " + string.Join(" ", result.Errors) + (modes is { Count: > 0 } ? $" This kind completes by: {string.Join(", ", modes)}." : string.Empty);
        }

        var saved = new CourseItemPartViewModel();

        await editor.FillAsync(saved, result.Item.Get<CourseItemPart>(nameof(CourseItemPart)), settings);

        return Json(new
        {
            message = Outcome(result),
            itemId = result.Item.ContentItemId,
            title = result.Item.DisplayText,
            kind = saved.KindDisplayName,
            completionMode = saved.CompletionMode,
            gradable = saved.Gradable,
            weight = saved.Weight,
            passMark = saved.PassMark,
            gradeCategoryId = saved.GradeCategoryId,
            freePreview = saved.FreePreview,
            afterItemId = saved.AfterItemId,
            opensFrom = Format(saved.OpensFrom),
            opensDaysAfterEnrollment = saved.OpensDaysAfterEnrollment,
        });
    }
}
