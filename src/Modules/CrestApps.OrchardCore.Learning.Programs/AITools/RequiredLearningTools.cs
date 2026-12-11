using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Programs.AITools;

/// <summary>
/// Lists the people a required-learning rule covers by state, as the rule's People page does
/// (<see cref="LearningProgramsPermissions.ManageRequiredLearning"/>).
/// </summary>
internal sealed class ListRequiredLearningPeopleTool : ProgramsToolBase
{
    public const string TheName = "listRequiredLearningPeople";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the people a required-learning rule covers, with their state (Required, InProgress, Overdue, Completed, Exempt, NotRequired), when it was required, the due date, the completion date and any exemption.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "requirementId": { "type": "string", "description": "The rule's id or name (listRecords with kind learningRequirement lists them)." },
            "state": { "type": "string", "enum": ["Required", "InProgress", "Overdue", "Completed", "Exempt", "NotRequired"], "description": "Optional. Only the people in this state." },
            "page": { "type": "integer", "description": "Optional. The page, from 1." },
            "pageSize": { "type": "integer", "description": "Optional. 1 to 50; 20 by default." }
          },
          "required": ["requirementId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningProgramsPermissions.ManageRequiredLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var rule = await FindRequirementAsync(services, Read(arguments, "requirementId"), cancellationToken);

        if (rule is null)
        {
            return "Nothing was found: no required-learning rule has this id or name.";
        }

        RequiredLearningState? state = null;

        if (Read(arguments, "state") is { } stateText)
        {
            if (!Enum.TryParse<RequiredLearningState>(stateText, ignoreCase: true, out var parsed))
            {
                return $"Nothing was listed: '{stateText}' is not a state. Use Required, InProgress, Overdue, Completed, Exempt or NotRequired.";
            }

            state = parsed;
        }

        var pageSize = Math.Clamp(ReadInt(arguments, "pageSize") ?? 20, 1, 50);
        var page = Math.Max(1, ReadInt(arguments, "page") ?? 1);
        var (count, items) = await services.GetRequiredService<IRequiredLearningService>().PageAsync(rule.ItemId, state, (page - 1) * pageSize, pageSize, cancellationToken);
        var names = await NamesAsync(services, items.Select(item => item.UserId), cancellationToken);
        var people = new List<object>();

        foreach (var assignment in items)
        {
            people.Add(new
            {
                assignmentId = assignment.ItemId,
                person = names.TryGetValue(assignment.UserId ?? string.Empty, out var name) ? name : assignment.UserId,
                state = assignment.State.ToString(),
                required = await LocalAsync(services, assignment.RequiredUtc),
                due = await LocalAsync(services, assignment.DueUtc),
                completed = await LocalAsync(services, assignment.CompletedUtc),
                exemption = assignment.Exemption is null ? null : new
                {
                    reason = assignment.Exemption.Reason,
                    grantedBy = assignment.Exemption.GrantedBy,
                    granted = await LocalAsync(services, assignment.Exemption.GrantedUtc),
                    hasEvidenceFile = !string.IsNullOrEmpty(assignment.Exemption.EvidenceFileId),
                },
                startError = assignment.StartError,
            });
        }

        return Json(new
        {
            rule = rule.Name,
            requires = await services.GetRequiredService<RequiredLearningAdmin>().GetTargetNameAsync(rule, cancellationToken),
            lastRun = await LocalAsync(services, rule.LastRunUtc),
            timeZone = await TimeZoneAsync(services),
            total = count,
            page,
            truncated = page * pageSize < count,
            people,
        });
    }
}

/// <summary>
/// Shows who a rule would cover and who already has it, before running it, as the rule's Preview page does.
/// </summary>
internal sealed class PreviewRequiredLearningTool : ProgramsToolBase
{
    public const string TheName = "previewRequiredLearning";

    private const int MaxPeople = 100;

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Shows who a required-learning rule covers today and who already has it required, without changing anything (up to 100 people by name, with the total).";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "requirementId": { "type": "string", "description": "The rule's id or name." }
          },
          "required": ["requirementId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningProgramsPermissions.ManageRequiredLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var rule = await FindRequirementAsync(services, Read(arguments, "requirementId"), cancellationToken);

        if (rule is null)
        {
            return "Nothing was found: no required-learning rule has this id or name.";
        }

        var preview = await services.GetRequiredService<RequiredLearningAdmin>().PreviewAsync(rule, MaxPeople, cancellationToken);

        return Json(new
        {
            rule = rule.Name,
            covered = preview.Count,
            alreadyRequired = preview.People.Count(person => person.AlreadyRequired),
            truncated = preview.Count > preview.People.Count,
            people = preview.People.Select(person => new { person = person.UserName, alreadyRequired = person.AlreadyRequired }),
        });
    }
}

/// <summary>
/// Runs a rule now, as its Run now button does: enrolls the newly required, drops the no-longer-required and tells them.
/// </summary>
internal sealed class RunRequiredLearningTool : ProgramsToolBase
{
    public const string TheName = "runRequiredLearning";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Runs a required-learning rule now: the newly covered people are required and enrolled (and told), the people it no longer covers are no longer required, and states are brought up to date. Returns the counts.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "requirementId": { "type": "string", "description": "The rule's id or name." }
          },
          "required": ["requirementId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningProgramsPermissions.ManageRequiredLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var rule = await FindRequirementAsync(services, Read(arguments, "requirementId"), cancellationToken);

        if (rule is null)
        {
            return "Nothing was run: no required-learning rule has this id or name.";
        }

        var result = await services.GetRequiredService<IRequiredLearningService>().RunAsync(rule.ItemId, user.Identity?.Name, cancellationToken);

        return Json(new
        {
            message = $"The rule covers {result.Covered} people: {result.Added} newly required, {result.Removed} no longer required, {result.Changed} states changed.",
            rule = rule.Name,
            covered = result.Covered,
            added = result.Added,
            removed = result.Removed,
            changed = result.Changed,
        });
    }
}

/// <summary>
/// Exempts a person from a rule with a reason, as the Exempt form does, without an evidence file (one is added on the
/// page).
/// </summary>
internal sealed class ExemptFromRequiredLearningTool : ProgramsToolBase
{
    public const string TheName = "exemptFromRequiredLearning";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Exempts a person from a required-learning rule, with a reason. A completed or no-longer-required person can't be exempted. An evidence file is added on the Exempt page, never here.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "assignmentId": { "type": "string", "description": "The person's assignment id (listRequiredLearningPeople returns it). Or give requirementId and person." },
            "requirementId": { "type": "string", "description": "The rule's id or name, with person." },
            "person": { "type": "string", "description": "The person's user name, e-mail or user id, with requirementId." },
            "reason": { "type": "string", "description": "Why the person is exempt." }
          },
          "required": ["reason"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningProgramsPermissions.ExemptFromRequiredLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var reason = Read(arguments, "reason");

        if (reason is null)
        {
            return "Nothing was changed: say why the person is exempt.";
        }

        var (assignment, refusal) = await FindAssignmentAsync(arguments, services, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var result = await services.GetRequiredService<RequiredLearningAdmin>().ExemptAsync(assignment.ItemId, reason, user.Identity?.Name, cancellationToken: cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was changed: a completed or no longer required person can't be exempted.";
        }

        return Json(new
        {
            message = "The person is exempt.",
            assignmentId = result.Assignment.ItemId,
            state = result.Assignment.State.ToString(),
        });
    }
}

/// <summary>
/// Takes an exemption back, as the Remove exemption button does: the person is required again and the exemption's
/// evidence file is deleted.
/// </summary>
internal sealed class RemoveRequiredLearningExemptionTool : ProgramsToolBase
{
    public const string TheName = "removeRequiredLearningExemption";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Takes an exemption back, so the person is required again (and enrolled again). The exemption's evidence file is deleted and can't be recovered.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "assignmentId": { "type": "string", "description": "The person's assignment id. Or give requirementId and person." },
            "requirementId": { "type": "string", "description": "The rule's id or name, with person." },
            "person": { "type": "string", "description": "The person's user name, e-mail or user id, with requirementId." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningProgramsPermissions.ExemptFromRequiredLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (assignment, refusal) = await FindAssignmentAsync(arguments, services, cancellationToken);

        if (refusal is not null)
        {
            return refusal;
        }

        var removed = await services.GetRequiredService<RequiredLearningAdmin>().RemoveExemptionAsync(assignment.ItemId, user.Identity?.Name, cancellationToken);

        if (removed is null)
        {
            return "Nothing was changed: the person is not exempt from this rule.";
        }

        return Json(new
        {
            message = "The exemption has been taken back; the person is required again.",
            assignmentId = removed.ItemId,
            state = removed.State.ToString(),
            due = await LocalAsync(services, removed.DueUtc),
        });
    }
}

/// <summary>
/// For a manager: the required learning of everyone reporting to them, directly or not, as the Team learning page shows
/// it (<see cref="LearningProgramsPermissions.ViewTeamLearning"/>). States and due dates only, never answers.
/// </summary>
internal sealed class GetTeamRequiredLearningTool : ProgramsToolBase
{
    public const string TheName = "getTeamRequiredLearning";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "For a manager: the required learning of everyone reporting to them, directly or not, with each item's state and due date. People with overdue learning come first, and overdue items first within a person. States and dates only, never answers or attempts.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningProgramsPermissions.ViewTeamLearning;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var report = await services.GetRequiredService<TeamLearningReader>().ReadAsync(UserIdOf(user), cancellationToken);

        if (!report.IsManager)
        {
            return "Nothing was found: the user is not linked to a staff member, so no one reports to them.";
        }

        var people = new List<(bool Overdue, object Row)>();

        foreach (var member in report.Members)
        {
            var items = new List<object>();

            foreach (var item in member.Items)
            {
                items.Add(new
                {
                    name = item.Name,
                    state = item.Assignment.State.ToString(),
                    due = await LocalAsync(services, item.Assignment.DueUtc),
                    completed = await LocalAsync(services, item.Assignment.CompletedUtc),
                });
            }

            people.Add((member.Items.Any(item => item.Assignment.State == RequiredLearningState.Overdue), new
            {
                person = member.Name,
                jobTitle = member.JobTitle,
                overdue = member.Items.Count(item => item.Assignment.State == RequiredLearningState.Overdue),
                items,
            }));
        }

        return Json(new
        {
            timeZone = await TimeZoneAsync(services),
            people = people.OrderBy(person => person.Overdue ? 0 : 1).Select(person => person.Row),
        });
    }
}
