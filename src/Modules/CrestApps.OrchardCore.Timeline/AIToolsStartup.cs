using CrestApps.Core.AI;
using CrestApps.OrchardCore.Timeline.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Timeline;

/// <summary>
/// Adds the Timeline AI tools when the Orchard Core AI Agent feature is on: reading the history of any record with a timeline, adding
/// an internal note to it, and redacting an entry (which asks for approval, as it can't be undone). Each tool acts as
/// the signed-in person, with the access the record's module gives on the timeline card.
/// </summary>
[Feature(TimelineConstants.Features.Timeline)]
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
        services.AddCoreAITool<GetTimelineTool>(GetTimelineTool.TheName)
            .WithTitle(S["Get timeline"])
            .WithDescription(S["Reads the history of one record, newest first: its notes, comments, replies and events, with who wrote them and when, for an account, contact or lead, an order, a ticket, a work order or any record with a timeline. Only the entries the user may read."])
            .WithCategory(S["Timeline"])
            .Selectable();

        services.AddCoreAITool<AddTimelineNoteTool>(AddTimelineNoteTool.TheName)
            .WithTitle(S["Add timeline note"])
            .WithDescription(S["Adds an internal note, which only staff read, to the timeline of an account, contact, lead, order, work order or other record, under the user's name, as the record's Notes card does. An @username in it notifies that user."])
            .WithCategory(S["Timeline"])
            .Selectable();

        services.AddCoreAITool<RedactTimelineEntryTool>(RedactTimelineEntryTool.TheName)
            .WithTitle(S["Redact Timeline Entry"])
            .WithDescription(S["Redacts one timeline entry, as the Redact button on a record's timeline does: its text and files are removed for good, and the entry stays with a mark of who redacted it and when. Needs Redact timeline entries and the right to read the entry. It can't be undone."])
            .WithCategory(S["Timeline"])
            .AsDestructive()
            .Selectable();
    }
}
