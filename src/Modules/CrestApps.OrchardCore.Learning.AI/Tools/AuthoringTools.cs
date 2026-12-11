using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Learning.AI.Services;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Coursework;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.AI.Tools;

/// <summary>
/// The base of the authoring assistant tools: they need <see cref="LearningAIPermissions.UseAuthoringAssistant"/>, check
/// what the Authoring assistant page checks on the items they read or make, and make only unpublished drafts for an
/// author to review.
/// </summary>
internal abstract class AuthoringToolBase : LearningToolBase
{
    /// <inheritdoc />
    protected override Permission Permission => LearningAIPermissions.UseAuthoringAssistant;

    /// <summary>
    /// Writes the answer of a draft.
    /// </summary>
    protected static string Answer(IServiceProvider services, AuthoringResult result, string success)
    {
        if (!result.Succeeded)
        {
            return result.Error switch
            {
                AuthoringResult.NoModel => "Nothing was drafted: no AI model is set up for this site. An administrator sets up an AI connection and deployment first.",
                AuthoringResult.NotFound => "Nothing was drafted: the lesson or question bank was not found.",
                _ => "Nothing was drafted: the model's answer could not be used, so nothing was saved. Try again.",
            };
        }

        var pathBase = PathBase(services);

        return Json(new
        {
            message = success,
            drafts = result.ContentItemIds.Select(id => new { id, editLink = $"{pathBase}/Admin/Contents/ContentItems/{Uri.EscapeDataString(id)}/Edit" }),
        });
    }

    /// <summary>
    /// Makes a new item of a type owned by the caller, to check the permission to edit it as the page does.
    /// </summary>
    protected static async Task<ContentItem> NewOwnedAsync(IServiceProvider services, ClaimsPrincipal user, string contentType)
    {
        var item = await services.GetRequiredService<IContentManager>().NewAsync(contentType);
        item.Owner = UserIdOf(user);

        return item;
    }

    /// <summary>
    /// Loads a lesson (a page, video or file lesson) by id, or <see langword="null"/>.
    /// </summary>
    protected static async Task<ContentItem> LoadLessonAsync(IServiceProvider services, string lessonId)
    {
        var lesson = string.IsNullOrEmpty(lessonId) ? null : await services.GetRequiredService<IContentManager>().GetAsync(lessonId, VersionOptions.Latest);

        return lesson is not null && LearningAuthoringAssistant.LessonTypes.Contains(lesson.ContentType) ? lesson : null;
    }
}

/// <summary>
/// Drafts an unpublished course with sections and draft lessons from a topic, as the Authoring assistant page does.
/// </summary>
internal sealed class DraftCourseOutlineTool : AuthoringToolBase
{
    public const string TheName = "draftCourseOutline";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Drafts a course with sections and lessons from a topic, an audience and a lesson count, for an author to review. The course and its lessons are drafts: nothing is published.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "topic": { "type": "string", "description": "What the course is about." },
            "audience": { "type": "string", "description": "Optional. Who it is for." },
            "lessonCount": { "type": "integer", "description": "Optional. 1 to 30; 6 by default." }
          },
          "required": ["topic"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await IsAllowedAsync(services, user, CommonPermissions.EditContent, await NewOwnedAsync(services, user, LearningConstants.ContentTypes.Course)))
        {
            return Denied(CommonPermissions.EditContent);
        }

        var topic = Read(arguments, "topic");

        if (topic is null)
        {
            return "Nothing was drafted: say what the course is about.";
        }

        var result = await services.GetRequiredService<LearningAuthoringAssistant>().DraftOutlineAsync(topic, Read(arguments, "audience"), ReadInt(arguments, "lessonCount") ?? 6, cancellationToken);

        return Answer(services, result, "A draft course with its outline and draft lessons was made. Nothing is published: review it, then publish the course and its lessons.");
    }
}

/// <summary>
/// Drafts questions from a lesson into a question bank, as the Authoring assistant page does: the questions are added
/// retired, from the lesson's text, never from an answer key.
/// </summary>
internal sealed class DraftQuizQuestionsTool : AuthoringToolBase
{
    public const string TheName = "draftQuizQuestions";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Drafts questions from a lesson's text into a question bank. They are added retired, so they are used only once an author reviews each one and brings it back. It never reads answer keys.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "lessonId": { "type": "string", "description": "The lesson's id (a page, video or file lesson)." },
            "bankId": { "type": "string", "description": "The question bank's id." },
            "count": { "type": "integer", "description": "Optional. How many questions; 5 by default." }
          },
          "required": ["lessonId", "bankId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (!await IsAllowedAsync(services, user, SurveysPermissions.ManageQuestionBanks))
        {
            return Denied(SurveysPermissions.ManageQuestionBanks);
        }

        var banks = services.GetService<ICatalog<QuestionBank>>();
        var bankId = Read(arguments, "bankId");
        var bank = banks is null || bankId is null ? null : await banks.FindByIdAsync(bankId, cancellationToken);
        var lesson = await LoadLessonAsync(services, Read(arguments, "lessonId"));

        if (lesson is null || bank is null)
        {
            return "Nothing was drafted: give a lesson (a page, video or file lesson) and a question bank that exist.";
        }

        if (!await IsAllowedAsync(services, user, CommonPermissions.ViewContent, lesson))
        {
            return Denied(CommonPermissions.ViewContent);
        }

        var result = await services.GetRequiredService<LearningAuthoringAssistant>().DraftQuestionsAsync(lesson, bank, ReadInt(arguments, "count") ?? 5, cancellationToken);

        if (!result.Succeeded)
        {
            return Answer(services, result, null);
        }

        return Json(new
        {
            message = $"{result.ContentItemIds.Count} draft questions were added to the bank. They are retired until an author reviews each one and brings it back.",
            bank = bank.Title ?? bank.Name,
            questionIds = result.ContentItemIds,
        });
    }
}

/// <summary>
/// Drafts an unpublished rubric (criteria and levels) for a task, as the Authoring assistant page does.
/// </summary>
internal sealed class DraftRubricTool : AuthoringToolBase
{
    public const string TheName = "draftRubric";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Drafts a rubric (criteria and levels) for the work it grades. The rubric is a draft: review it, then publish it.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "task": { "type": "string", "description": "The work the rubric grades." },
            "criteriaCount": { "type": "integer", "description": "Optional. How many criteria; 4 by default." }
          },
          "required": ["task"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(CourseworkConstants.ContentTypes.Rubric) is null)
        {
            return "Nothing was drafted: rubrics need the Learning Coursework feature.";
        }

        if (!await IsAllowedAsync(services, user, CommonPermissions.EditContent, await NewOwnedAsync(services, user, CourseworkConstants.ContentTypes.Rubric)))
        {
            return Denied(CommonPermissions.EditContent);
        }

        var task = Read(arguments, "task");

        if (task is null)
        {
            return "Nothing was drafted: describe the work the rubric grades.";
        }

        var result = await services.GetRequiredService<LearningAuthoringAssistant>().DraftRubricAsync(task, ReadInt(arguments, "criteriaCount") ?? 4, cancellationToken);

        return Answer(services, result, "A draft rubric was made. It is not published: review it, then publish it.");
    }
}

/// <summary>
/// Drafts a translated copy of a lesson (its title and body) into a language, as the Authoring assistant page does.
/// Only lessons are translated.
/// </summary>
internal sealed class TranslateCourseItemTool : AuthoringToolBase
{
    public const string TheName = "translateCourseItem";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Drafts a translated copy of a lesson (a page, video or file lesson: its title and body) into a language. The copy is a draft, not in the course outline yet: review it, add it to the outline with saveCourseOutline, then publish it. Other course items are not translated.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "lessonId": { "type": "string", "description": "The lesson's id." },
            "language": { "type": "string", "description": "The language to translate into, such as French or fr-CA." }
          },
          "required": ["lessonId", "language"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var lesson = await LoadLessonAsync(services, Read(arguments, "lessonId"));
        var language = Read(arguments, "language");

        if (lesson is null || language is null)
        {
            return "Nothing was drafted: give a lesson (a page, video or file lesson; other course items are not translated) and the language.";
        }

        if (!await IsAllowedAsync(services, user, CommonPermissions.EditContent, lesson))
        {
            return Denied(CommonPermissions.EditContent);
        }

        var result = await services.GetRequiredService<LearningAuthoringAssistant>().TranslateAsync(lesson, language, cancellationToken);

        return Answer(services, result, "A draft translated copy of the lesson was made. It is not published and not in the course outline yet: review it, then add it to the outline and publish it.");
    }
}
