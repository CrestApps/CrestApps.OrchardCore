using CrestApps.Core.AI;
using CrestApps.OrchardCore.Learning.AITools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning;

/// <summary>
/// Registers the course authoring AI tools of the Learning feature when the Orchard Core AI Agent feature is on: find
/// and read courses, create a course and add its items, change their settings, staff and outline, and a course item's settings, through the course editors'
/// services and checks. Each tool needs <c>EditContent</c> on the course or item, which course staff hold for their own
/// courses; the staff and the enrollment mode change only for someone who may change them.
/// </summary>
[Feature(LearningConstants.Features.Learning)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AuthoringAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuthoringAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AuthoringAIToolsStartup(IStringLocalizer<AuthoringAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<FindCoursesTool>(FindCoursesTool.TheName)
            .WithTitle(S["Find Courses"])
            .WithDescription(S["Finds courses by title or code, among the courses the user may manage or teaches."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<GetCourseTool>(GetCourseTool.TheName)
            .WithTitle(S["Get Course"])
            .WithDescription(S["Reads a course: settings, enrollment mode, dates, pass mark, staff, prerequisites, completion criteria, the outline with its items, and enrollment counts."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<SaveCourseSettingsTool>(SaveCourseSettingsTool.TheName)
            .WithTitle(S["Save Course Settings"])
            .WithDescription(S["Changes a course's settings with the course editor's checks. The enrollment key is typed in the editor, never in the chat."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<SetCourseStaffTool>(SetCourseStaffTool.TheName)
            .WithTitle(S["Set Course Staff"])
            .WithDescription(S["Sets a course's instructors, assistants, graders and observers."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<CreateCourseTool>(CreateCourseTool.TheName)
            .WithTitle(S["Create Course"])
            .WithDescription(S["Creates a course with a title, summary and description, published unless asked for a draft."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<AddCourseItemsTool>(AddCourseItemsTool.TheName)
            .WithTitle(S["Add Course Items"])
            .WithDescription(S["Adds new lessons, quizzes and other course items to a course, or existing items, and places them in its outline's sections."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<SaveCourseOutlineTool>(SaveCourseOutlineTool.TheName)
            .WithTitle(S["Save Course Outline"])
            .WithDescription(S["Arranges a course: its sections, the order of the items in each, and whether each is required."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<SaveCourseItemSettingsTool>(SaveCourseItemSettingsTool.TheName)
            .WithTitle(S["Save Course Item Settings"])
            .WithDescription(S["Changes a course item's settings: how it completes, grading, pass mark and when it opens."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();
    }
}
