using CrestApps.Core.AI;
using CrestApps.OrchardCore.Learning.Classes.AITools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Classes;

/// <summary>
/// Registers the class AI tools when Learning Classes and the Orchard Core AI Agent feature are on: the staff tools of
/// the class session pages (sessions, the editor, cancelling, the roster and attendance), which check
/// <see cref="Services.ClassesAdminScope"/> on the class, and the learner's own tools of the class panel, which act only
/// on the signed-in learner's own enrollment.
/// </summary>
[Feature(ClassesConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListClassSessionsTool>(ListClassSessionsTool.TheName)
            .WithTitle(S["List Class Sessions"])
            .WithDescription(S["Lists a class's sessions with dates, capacity, places taken, waitlist and registration window."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<GetClassSessionRosterTool>(GetClassSessionRosterTool.TheName)
            .WithTitle(S["Get Class Session Roster"])
            .WithDescription(S["Shows a class session's roster with each person's attendance and minutes, and its waitlist."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<RecordClassAttendanceTool>(RecordClassAttendanceTool.TheName)
            .WithTitle(S["Record Class Attendance"])
            .WithDescription(S["Marks attendance and minutes for people on a class session's roster, which completes the class for those who attended."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<SaveClassSessionTool>(SaveClassSessionTool.TheName)
            .WithTitle(S["Save Class Session"])
            .WithDescription(S["Adds or changes a class session: title, meeting times, capacity, location or meeting link, registration window and waitlist. Moving a booked session tells its learners."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite()
            .RequireApproval();

        services.AddCoreAITool<CancelClassSessionTool>(CancelClassSessionTool.TheName)
            .WithTitle(S["Cancel Class Session"])
            .WithDescription(S["Cancels a class session with a reason; its registrations and waitlist are cancelled and the learners told."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<ListMyClassSessionsTool>(ListMyClassSessionsTool.TheName)
            .WithTitle(S["List My Class Sessions"])
            .WithDescription(S["For the signed-in learner: the sessions of a class in their course, places left, the registration window, and their own place."])
            .WithCategory(S["Learning"])
            .Selectable();

        services.AddCoreAITool<RegisterMeForClassSessionTool>(RegisterMeForClassSessionTool.TheName)
            .WithTitle(S["Register Me for Class Session"])
            .WithDescription(S["For the signed-in learner: registers for a class session, or joins its waitlist when it is full."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<AcceptMyClassPlaceTool>(AcceptMyClassPlaceTool.TheName)
            .WithTitle(S["Accept My Class Place"])
            .WithDescription(S["For the signed-in learner: accepts a class place offered from the waitlist."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();

        services.AddCoreAITool<CancelMyClassRegistrationTool>(CancelMyClassRegistrationTool.TheName)
            .WithTitle(S["Cancel My Class Registration"])
            .WithDescription(S["For the signed-in learner: gives up their place or waitlist spot in a class."])
            .WithCategory(S["Learning"])
            .Selectable()
            .AsWrite();
    }
}
