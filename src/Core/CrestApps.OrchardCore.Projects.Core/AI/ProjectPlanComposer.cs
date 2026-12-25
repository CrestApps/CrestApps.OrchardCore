using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Suggestions.Services;

namespace CrestApps.OrchardCore.Projects.Core.AI;

/// <summary>
/// A line of a quote's scope the plan reads.
/// </summary>
/// <param name="Name">The line's name.</param>
/// <param name="Description">Its description.</param>
/// <param name="Hours">Its hours, when it is labor.</param>
/// <param name="WorkRoleId">Its work role.</param>
public sealed record ProjectPlanLine(string Name, string Description, decimal? Hours, string WorkRoleId);

/// <summary>
/// A work role a plan's task may ask for.
/// </summary>
/// <param name="Id">The role's id.</param>
/// <param name="Name">Its name.</param>
public sealed record ProjectPlanRole(string Id, string Name);

/// <summary>
/// Drafts a project plan (phases and tasks) from a quote's scope. What the model reads is the scope and lines of one
/// quote, without people's names; what it answers is checked here: phases nest at most
/// <see cref="ProjectsConstants.MaxPhaseDepth"/> deep, a task asks for a work role of the list or none (never a
/// person), and the project the plan becomes is in planning.
/// </summary>
public static class ProjectPlanComposer
{
    /// <summary>The prompt template.</summary>
    public const string Template = "projects-plan-draft";

    /// <summary>What replaces a removed name.</summary>
    public const string Replacement = "[removed]";

    /// <summary>The most tasks a draft keeps.</summary>
    public const int MaxTasks = 200;

    /// <summary>
    /// Writes the input: the scope, the lines and the work roles, with people's names taken out.
    /// </summary>
    /// <param name="scope">The quote's scope.</param>
    /// <param name="lines">Its lines.</param>
    /// <param name="roles">The work roles.</param>
    /// <param name="removedTerms">The names to take out.</param>
    /// <returns>The input.</returns>
    public static string Input(string scope, IEnumerable<ProjectPlanLine> lines, IEnumerable<ProjectPlanRole> roles, IReadOnlyCollection<string> removedTerms)
    {
        string Clean(string text)
            => string.IsNullOrWhiteSpace(text) ? null : AISuggestionGuards.RemoveTerms(text.Trim(), removedTerms, Replacement);

        return AISuggestionGuards.ToInput(new
        {
            scope = Clean(scope) ?? string.Empty,
            lines = (lines ?? []).Select(line => new { name = Clean(line.Name), description = Clean(line.Description), hours = line.Hours, workRole = line.WorkRoleId }),
            workRoles = (roles ?? []).Select(role => new { id = role.Id, name = role.Name }),
        });
    }

    /// <summary>
    /// Reads the plan: phases (with their parents) and tasks, a work role of the list or none for each task.
    /// </summary>
    /// <param name="answer">The model's answer.</param>
    /// <param name="roleIds">The work roles a task may ask for.</param>
    /// <param name="unreadable">The error when the answer has no plan.</param>
    /// <returns>The reading.</returns>
    public static AISuggestionReading Read(string answer, IReadOnlyCollection<string> roleIds, string unreadable)
    {
        if (AISuggestionGuards.ReadJsonObject(answer) is not { } value || value["phases"] is not JsonArray top || top.Count == 0)
        {
            return new AISuggestionReading { Error = unreadable };
        }

        var phases = new JsonArray();
        var tasks = new JsonArray();
        var text = new StringBuilder();
        var deepest = 0;

        void Walk(JsonArray items, string parentId, int depth)
        {
            foreach (var item in items.OfType<JsonObject>())
            {
                if (phases.Count >= ProjectsConstants.MaxPhases || AISuggestionGuards.String(item, "name") is not { Length: > 0 } name)
                {
                    continue;
                }

                // Deeper than the limit, a phase's tasks join the deepest phase allowed.
                var nested = depth > ProjectsConstants.MaxPhaseDepth;
                var phaseId = parentId;

                if (!nested)
                {
                    phaseId = "phase-" + (phases.Count + 1).ToString(CultureInfo.InvariantCulture);
                    deepest = Math.Max(deepest, depth);
                    phases.Add(new JsonObject { ["id"] = phaseId, ["name"] = Trim(name), ["parentId"] = parentId, ["depth"] = depth });
                    text.Append(' ', (depth - 1) * 2).Append("- ").AppendLine(Trim(name));
                }

                foreach (var task in (item["tasks"] as JsonArray ?? []).OfType<JsonObject>())
                {
                    if (tasks.Count >= MaxTasks || AISuggestionGuards.String(task, "title") is not { Length: > 0 } title)
                    {
                        continue;
                    }

                    // A task asks for a work role, never a person: anything else is dropped.
                    var role = AISuggestionGuards.String(task, "workRole");
                    role = role is not null && roleIds.Contains(role) ? role : null;
                    var hours = task["hours"] is JsonValue number && number.TryGetValue<decimal>(out var parsed) && parsed > 0 && parsed <= 10_000 ? parsed : (decimal?)null;

                    tasks.Add(new JsonObject { ["title"] = Trim(title), ["phaseId"] = phaseId, ["workRole"] = role, ["hours"] = hours });
                    text.Append(' ', Math.Min(depth, ProjectsConstants.MaxPhaseDepth) * 2).Append("- [ ] ").AppendLine(Trim(title));
                }

                if (item["phases"] is JsonArray children)
                {
                    Walk(children, phaseId, depth + 1);
                }
            }
        }

        Walk(top, null, 1);

        if (phases.Count == 0)
        {
            return new AISuggestionReading { Error = unreadable };
        }

        return new AISuggestionReading
        {
            Text = text.ToString().TrimEnd(),
            Result = new JsonObject
            {
                ["projectStatus"] = "Planning",
                ["phases"] = phases,
                ["tasks"] = tasks,
                ["maxDepth"] = deepest,
                ["projectId"] = null,
            },
        };
    }

    private static string Trim(string value)
        => value.Length > 200 ? value[..200] : value;
}
