using System.Globalization;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Templates.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Handlers;

/// <summary>
/// Ends the instructions of every agent with today's date. An agent sees only the job it was handed, so without it a job
/// that says "Friday" or "November" is looked up in the year the model remembers.
/// </summary>
/// <remarks>
/// Only agents get it. The author of a chat profile decides what the profile is told, and writes the date with Liquid.
/// </remarks>
internal sealed class AgentDateCompletionContextBuilderHandler : IAICompletionContextBuilderHandler
{
    /// <summary>
    /// The id of the prompt template that says the date.
    /// </summary>
    public const string PromptId = "agent-current-date";

    private readonly ITemplateService _templateService;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentDateCompletionContextBuilderHandler"/> class.
    /// </summary>
    /// <param name="templateService">Renders the prompt template.</param>
    /// <param name="localClock">The clock of the user's or the site's time zone.</param>
    public AgentDateCompletionContextBuilderHandler(
        ITemplateService templateService,
        ILocalClock localClock)
    {
        _templateService = templateService;
        _localClock = localClock;
    }

    /// <inheritdoc/>
    public Task BuildingAsync(AICompletionContextBuildingContext context)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public async Task BuiltAsync(AICompletionContextBuiltContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Resource is not AIProfile { Type: AIProfileType.Agent })
        {
            return;
        }

        // Without the hour, so the instructions stay the same all day and the model's provider can keep them cached.
        var today = (await _localClock.GetLocalNowAsync()).ToString("dddd, yyyy-MM-dd", CultureInfo.InvariantCulture);
        var instructions = context.Context.SystemMessage;

        // The author wrote the date already.
        if (instructions?.Contains(today, StringComparison.Ordinal) == true)
        {
            return;
        }

        var date = await _templateService.RenderAsync(PromptId, new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
        {
            ["today"] = today,
        });

        context.Context.SystemMessage = string.IsNullOrEmpty(instructions) ? date : $"{instructions}\n\n{date}";
    }
}
