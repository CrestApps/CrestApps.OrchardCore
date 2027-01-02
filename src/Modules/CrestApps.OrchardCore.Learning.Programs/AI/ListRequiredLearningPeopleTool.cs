using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Programs.AI;

/// <summary>
/// Lists who required training covers and how far each person is.
/// </summary>
internal sealed class ListRequiredLearningPeopleTool : SignedInAITool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listRequiredLearningPeople";

    private static readonly JsonElement _schema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "rule": { "type": "string", "description": "{{RequiredLearningAIRecords.RuleDescription}} Left out, every rule." },
            "person": { "type": "string", "description": "Only this person: the user name, email address or name, or 'me' for the signed-in user." },
            "state": { "type": "string", "enum": ["Required", "InProgress", "Overdue", "Completed", "Exempt", "NotRequired"], "description": "Required is not started; Overdue is past the due date and not completed; NotRequired left the group before completing it." },
            "page": { "type": "integer", "description": "The page, from 1." },
            "pageSize": { "type": "integer", "description": "How many a page has." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the people required training covers, as the rule's 'People' page does: for each person the training, the state (not started, in progress, overdue, completed, exempt), the due date, and why they could not be enrolled. Filter by rule, person or state; with state Overdue it answers who is late on required training.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was listed";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        RequiredLearningState? state = null;

        if (AIModuleTools.ReadString(arguments, "state") is { } stateText)
        {
            if (!Enum.TryParse<RequiredLearningState>(stateText, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return Refuse($"'{stateText}' is not a state. Use {string.Join(", ", Enum.GetNames<RequiredLearningState>())}.");
            }

            state = parsed;
        }

        var service = services.GetRequiredService<IRequiredLearningService>();
        IReadOnlyList<LearningRequirement> rules;

        if (AIModuleTools.ReadString(arguments, "rule") is { } ruleText)
        {
            var (rule, problem) = await RequiredLearningAIRecords.FindRuleAsync(services, ruleText, cancellationToken);

            if (rule is null)
            {
                return Refuse(problem);
            }

            rules = [rule];
        }
        else
        {
            rules = [.. (await service.ListAsync(cancellationToken)).OrderBy(rule => rule.Name, StringComparer.CurrentCultureIgnoreCase)];
        }

        var (page, pageSize) = AIModuleTools.ReadPaging(arguments);
        int total;
        IReadOnlyList<RequiredLearningAssignment> items;

        if (AIModuleTools.ReadString(arguments, "person") is { } personText)
        {
            var (person, problem) = await services.GetRequiredService<PersonLookup>().FindPersonAsync(personText, caller, cancellationToken);

            if (person is null)
            {
                return Refuse(problem);
            }

            var own = (await service.ListForUsersAsync([person.UserId], cancellationToken))
                .Where(assignment => (state is null || assignment.State == state) && rules.Any(rule => rule.ItemId == assignment.RequirementId))
                .ToArray();

            total = own.Length;
            items = [.. own.Skip((page - 1) * pageSize).Take(pageSize)];
        }
        else
        {
            (total, items) = await PageAsync(service, rules, state, page, pageSize, cancellationToken);
        }

        return AIModuleTools.Json(new
        {
            total,
            page,
            pageSize,
            people = await DescribeAsync(services, rules, items, cancellationToken),
            more = page * pageSize < total ? true : (bool?)null,
        });
    }

    // The states are paged by rule: the pages of several rules follow each other.
    private static async Task<(int Total, IReadOnlyList<RequiredLearningAssignment> Items)> PageAsync(
        IRequiredLearningService service,
        IReadOnlyList<LearningRequirement> rules,
        RequiredLearningState? state,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var items = new List<RequiredLearningAssignment>();
        var skip = (page - 1) * pageSize;
        var total = 0;

        foreach (var rule in rules)
        {
            var (count, found) = await service.PageAsync(rule.ItemId, state, Math.Max(0, skip - total), Math.Max(1, pageSize - items.Count), cancellationToken);

            if (items.Count < pageSize && skip < total + count)
            {
                items.AddRange(found);
            }

            total += count;
        }

        return (total, items);
    }

    private static async Task<List<object>> DescribeAsync(IServiceProvider services, IReadOnlyList<LearningRequirement> rules, IReadOnlyList<RequiredLearningAssignment> items, CancellationToken cancellationToken)
    {
        var localClock = services.GetRequiredService<ILocalClock>();
        var errors = services.GetRequiredService<RequiredLearningStartErrorText>();
        var admin = services.GetRequiredService<RequiredLearningRules>();
        var people = await RequiredLearningAIRecords.GetPeopleAsync(services, items.Select(item => item.UserId), cancellationToken);
        var trainings = new Dictionary<string, string>(StringComparer.Ordinal);
        var described = new List<object>();

        foreach (var item in items)
        {
            var rule = rules.First(candidate => candidate.ItemId == item.RequirementId);

            if (!trainings.TryGetValue(rule.ItemId, out var training))
            {
                trainings[rule.ItemId] = training = await admin.GetTargetNameAsync(rule, cancellationToken);
            }

            described.Add(new
            {
                person = RequiredLearningAIRecords.NameOf(people, item.UserId),
                rule = rule.Name,
                ruleId = rule.ItemId,
                training,
                state = item.State.ToString(),
                required = await AIModuleTools.ToLocalAsync(localClock, item.RequiredUtc),
                due = await AIModuleTools.ToLocalAsync(localClock, item.DueUtc),
                completed = await AIModuleTools.ToLocalAsync(localClock, item.CompletedUtc),
                exemptBecause = item.State == RequiredLearningState.Exempt ? item.Exemption?.Reason : null,
                notEnrolledBecause = item.IsOpen ? errors.Get(item.StartError) : null,
                ruleIsOff = rule.Enabled ? (bool?)null : true,
            });
        }

        return described;
    }
}
