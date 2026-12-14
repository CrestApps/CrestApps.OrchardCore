using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning;

/// <summary>
/// Adds the Learning Authoring Agent while the Learning and AI Agent features are on: find and read courses, create a
/// course and add its items, their settings, staff, outline and items, AI drafts of outlines, questions, rubrics and translations, coursework settings,
/// LTI external tools and learning package imports. Tools of a feature that is off (Learning Authoring Assistant,
/// Learning Coursework, External Tools, the package features) are named by string and skipped.
/// </summary>
[Feature(LearningConstants.Features.Learning)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AuthoringAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "learning-authoring-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuthoringAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AuthoringAgentStartup(IStringLocalizer<AuthoringAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Learning Authoring Agent"];
            agent.Description = S["Works with building courses for course authors and staff: finds and reads courses, creates a course and adds its lessons, quizzes and other items, changes their settings, enrollment mode, dates, pass mark and completion, sets their staff, arranges their outline of sections and items, changes a course item's settings, drafts course outlines, quiz questions, rubrics and lesson translations with AI for an author to review, changes a coursework item's settings, registers and removes LTI external tools, and imports SCORM or cmi5 packages from the media library. Hand it any job about what a course contains or how it is set up. Pass the course or item and what to change."];
            agent.Instructions = """
                You build and arrange courses for course authors and staff. Course staff work only on their own courses.
                - findCourses finds a course by title or code; getCourse reads everything about it, including its outline, its items' ids and whether the user may change the enrollment mode and staff.
                - saveCourseSettings changes settings with the editor's checks; only what you give changes, and 'clear' empties fields. setCourseStaff sets instructors, assistants, graders and observers. Changing the staff or the enrollment mode needs Manage courses or being an instructor of the course: when a tool refuses, say so plainly.
                - Never ask for or accept an enrollment key in the chat: the author types it in the course editor.
                - createCourse creates a course (published unless saveAsDraft) and returns its id. addCourseItems adds new items (a course item type such as PageLesson or QuizLesson, a title and body text) or existing course items to a course, and places each in a section by its title. Build a whole course with createCourse, then one addCourseItems call with every item and its section. A new quiz or course survey is saved as a draft, because its survey starts with the template's sample questions: say so, and that its questions are written with the survey tools before it is published.
                - saveCourseOutline sets the sections in order and places the course's items in them. saveCourseItemSettings changes how one item completes, its grading and when it opens. saveCourseworkSettings changes a coursework item's hand-in and grading settings.
                - draftCourseOutline, draftQuizQuestions, draftRubric and translateCourseItem make drafts for an author to review; nothing they make is published. Say so.
                - listExternalTools, saveExternalTool and deleteExternalTool manage LTI tools; keys and secrets are never shown or typed in the chat.
                - importLearningPackage imports a SCORM or cmi5 package that is already in the media library into a course item as a draft.
                - A change to a published course with no pending draft is published; otherwise it is kept in the draft. Report which, as the tool says.
                - Dates are in the user's time zone ('yyyy-MM-ddTHH:mm'). Never claim a change a tool did not make.
                """;

            agent.AddTools(
                "findCourses",
                "getCourse",
                "createCourse",
                "addCourseItems",
                "saveCourseSettings",
                "saveCourseOutline",
                "setCourseStaff",
                "saveCourseItemSettings",
                "draftCourseOutline",
                "draftQuizQuestions",
                "draftRubric",
                "translateCourseItem",
                "listExternalTools",
                "saveExternalTool",
                "deleteExternalTool",
                "saveCourseworkSettings",
                "importLearningPackage");
        });
    }
}
