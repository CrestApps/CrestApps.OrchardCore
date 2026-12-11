using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Coursework.Models;
using CrestApps.OrchardCore.Learning.Coursework.Services;
using CrestApps.OrchardCore.Learning.Coursework.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Coursework.AITools;

/// <summary>
/// Changes the settings of a coursework item, as its Coursework card does (<see cref="CourseworkSettingsEditor"/>), for
/// a person who may edit the item (<see cref="CommonPermissions.EditContent"/>). Only the settings given change.
/// </summary>
internal sealed class SaveCourseworkSettingsTool : LearningToolBase
{
    public const string TheName = "saveCourseworkSettings";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Changes the settings of a coursework item: the due date, the late penalty a day and its maximum, how many days after the due date it closes, what it takes (Text, Files, TextAndFiles, or SignOff when a grader signs it off), the file types, size and count, whether work can be handed in again before grading, and the rubric or the points it is graded out of. Only the settings given change; the rules of the Coursework card apply.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "courseworkId": { "type": "string", "description": "The coursework item's content item id." },
            "due": { "type": "string", "description": "Optional. The due date, 'yyyy-MM-ddTHH:mm' in the user's time zone, or 'none' for no due date." },
            "latePenaltyPercentPerDay": { "type": "number", "description": "Optional. The late penalty a day, 0 to 100." },
            "maxLatePenaltyPercent": { "type": "number", "description": "Optional. The largest late penalty, 0 to 100." },
            "closeAfterDays": { "type": "integer", "description": "Optional. Days after the due date it stops taking work; -1 never closes." },
            "submissionType": { "type": "string", "enum": ["Text", "Files", "TextAndFiles", "SignOff"], "description": "Optional. What the learner hands in." },
            "allowedExtensions": { "type": "string", "description": "Optional. The file types, such as '.pdf, .docx'." },
            "maxFileSizeMb": { "type": "integer", "description": "Optional. The largest file, in MB." },
            "maxFiles": { "type": "integer", "description": "Optional. The most files a submission takes." },
            "allowResubmission": { "type": "boolean", "description": "Optional. Whether work can be handed in again until it is graded." },
            "rubricId": { "type": "string", "description": "Optional. A published rubric's content item id, or 'none' to grade by points." },
            "maxPoints": { "type": "number", "description": "Optional. The points the work is graded out of, without a rubric." }
          },
          "required": ["courseworkId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => null;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var courseworkId = Read(arguments, "courseworkId");
        var contentManager = services.GetRequiredService<IContentManager>();
        var coursework = courseworkId is null ? null : await contentManager.GetAsync(courseworkId, VersionOptions.Latest);

        if (coursework?.Has<CourseworkPart>() != true)
        {
            return $"Nothing was saved: '{courseworkId}' is not a coursework item.";
        }

        if (!await IsAllowedAsync(services, user, CommonPermissions.EditContent, coursework))
        {
            return Denied(CommonPermissions.EditContent);
        }

        var editor = services.GetRequiredService<CourseworkSettingsEditor>();
        var part = coursework.Get<CourseworkPart>(nameof(CourseworkPart));
        var model = new CourseworkPartViewModel();

        await editor.FillAsync(model, part);

        var problem = ApplyArguments(arguments, model);

        if (problem is not null)
        {
            return "Nothing was saved: " + problem;
        }

        // The rules are checked on a scratch copy, so a refused change never touches the item.
        var problems = await editor.ApplyAsync(new CourseworkPart(), model);

        if (problems.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", problems.Select(entry => entry.Message.Value));
        }

        await editor.ApplyAsync(part, model);
        coursework.Apply(part);
        await contentManager.UpdateAsync(coursework);

        var saved = new CourseworkPartViewModel();

        await editor.FillAsync(saved, part);

        return Json(new
        {
            message = coursework.Published
                ? "The coursework settings are saved."
                : "The coursework settings are saved in the item's draft; they apply once the item is published.",
            coursework = coursework.DisplayText,
            due = saved.Due?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            timeZone = await TimeZoneAsync(services),
            latePenaltyPercentPerDay = part.LatePenaltyPercentPerDay,
            maxLatePenaltyPercent = part.MaxLatePenaltyPercent,
            closeAfterDays = part.CloseAfterDays,
            submissionType = part.SubmissionType.ToString(),
            allowedExtensions = part.AllowedExtensions,
            maxFileSizeMb = part.MaxFileSizeMb,
            maxFiles = part.MaxFiles,
            allowResubmission = part.AllowResubmission,
            rubricId = part.RubricId,
            maxPoints = part.MaxPoints,
        });
    }

    // Puts the given settings on the editor's fields; the ones left out keep their values.
    private static string ApplyArguments(AIFunctionArguments arguments, CourseworkPartViewModel model)
    {
        if (Read(arguments, "due") is { } dueText)
        {
            if (string.Equals(dueText, "none", StringComparison.OrdinalIgnoreCase))
            {
                model.Due = null;
            }
            else if (DateTime.TryParse(dueText, CultureInfo.InvariantCulture, DateTimeStyles.None, out var due))
            {
                model.Due = dueText.Length <= 10 ? due.Date.AddDays(1).AddMinutes(-1) : due;
            }
            else
            {
                return "write the due date as 'yyyy-MM-ddTHH:mm', or 'none'.";
            }
        }

        if (ReadDecimal(arguments, "latePenaltyPercentPerDay") is { } penalty)
        {
            model.LatePenaltyPercentPerDay = penalty;
        }

        if (ReadDecimal(arguments, "maxLatePenaltyPercent") is { } maxPenalty)
        {
            model.MaxLatePenaltyPercent = maxPenalty;
        }

        if (ReadInt(arguments, "closeAfterDays") is { } closeAfter)
        {
            model.CloseAfterDays = closeAfter < 0 ? null : closeAfter;
        }

        if (Read(arguments, "submissionType") is { } typeText)
        {
            if (!Enum.TryParse<CourseworkSubmissionType>(typeText, ignoreCase: true, out var type) || !Enum.IsDefined(type))
            {
                return $"'{typeText}' is not what coursework takes. Use Text, Files, TextAndFiles or SignOff.";
            }

            model.SubmissionType = type;
        }

        if (Read(arguments, "allowedExtensions") is { } extensions)
        {
            model.AllowedExtensions = extensions;
        }

        if (ReadInt(arguments, "maxFileSizeMb") is { } size)
        {
            model.MaxFileSizeMb = size;
        }

        if (ReadInt(arguments, "maxFiles") is { } files)
        {
            model.MaxFiles = files;
        }

        if (ReadBool(arguments, "allowResubmission") is { } resubmission)
        {
            model.AllowResubmission = resubmission;
        }

        if (Read(arguments, "rubricId") is { } rubricId)
        {
            model.RubricId = string.Equals(rubricId, "none", StringComparison.OrdinalIgnoreCase) ? null : rubricId;
        }

        if (ReadDecimal(arguments, "maxPoints") is { } maxPoints)
        {
            model.MaxPoints = maxPoints;
        }

        return null;
    }
}
