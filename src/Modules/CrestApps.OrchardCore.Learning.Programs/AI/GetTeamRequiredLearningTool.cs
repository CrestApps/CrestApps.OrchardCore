using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Programs.AI;

/// <summary>
/// Shows a manager the required training of the people who report to them.
/// </summary>
internal sealed class GetTeamRequiredLearningTool : SignedInAITool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getTeamRequiredLearning";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "openOnly": { "type": "boolean", "description": "true shows only the people who still have to do something, with only that." },
            "page": { "type": "integer", "description": "The page, from 1." },
            "pageSize": { "type": "integer", "description": "How many people a page has." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows the signed-in manager the required training of the people who report to them, directly or not, as the 'Team learning' page does: each person's training with its state and due date. Nobody else's team can be shown.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was listed";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!AIModuleTools.TryReadBool(arguments, "openOnly", out var openOnly))
        {
            return Refuse("openOnly must be true or false.");
        }

        if (await services.GetRequiredService<TeamLearningReader>().ReadAsync(UserIdOf(caller), cancellationToken) is not { } team)
        {
            return Refuse("the user is not in the staff directory, so nobody reports to them.");
        }

        var localClock = services.GetRequiredService<ILocalClock>();
        var (page, pageSize) = AIModuleTools.ReadPaging(arguments);
        var members = team
            .Select(member => (member.Name, member.JobTitle, Items: member.Items.Where(item => openOnly != true || item.State is RequiredLearningState.Required or RequiredLearningState.InProgress or RequiredLearningState.Overdue).ToArray()))
            .Where(member => openOnly != true || member.Items.Length > 0)
            .ToArray();
        var people = new List<object>();

        foreach (var member in members.Skip((page - 1) * pageSize).Take(pageSize))
        {
            var training = new List<object>();

            foreach (var item in member.Items)
            {
                training.Add(new
                {
                    name = item.Name,
                    state = item.State.ToString(),
                    due = await AIModuleTools.ToLocalAsync(localClock, item.DueUtc),
                    completed = await AIModuleTools.ToLocalAsync(localClock, item.CompletedUtc),
                });
            }

            people.Add(new { person = member.Name, jobTitle = member.JobTitle, training });
        }

        return AIModuleTools.Json(new
        {
            reports = team.Count,
            overdue = team.Sum(member => member.Items.Count(item => item.State == RequiredLearningState.Overdue)),
            total = members.Length,
            page,
            pageSize,
            people,
            more = page * pageSize < members.Length ? true : (bool?)null,
            message = team.Count == 0 ? "Nobody with a user account reports to the user." : null,
        });
    }
}
