using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Users.Core;
using CrestApps.OrchardCore.Users.Core.Audiences;
using CrestApps.OrchardCore.Users.Core.Cohorts;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Users.AI.Audiences;

/// <summary>
/// An audience AI tool: it needs <c>ManageUserAudiences</c>, as every Audiences page does.
/// </summary>
internal abstract class UserAudienceAIToolBase : AudienceAIToolBase
{
    /// <inheritdoc/>
    protected override Permission Permission => UserPermissions.ManageUserAudiences;

    /// <summary>
    /// Finds an audience by technical name or by the name people see, without regard to case.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="key">The name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The audience, or <see langword="null"/>.</returns>
    protected static async Task<UserAudienceSummary> FindAudienceAsync(IServiceProvider services, string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var audiences = await services.GetRequiredService<IUserAudienceService>().ListAsync(cancellationToken);

        return audiences.FirstOrDefault(audience => string.Equals(audience.Name, key.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? audiences.FirstOrDefault(audience => string.Equals(audience.DisplayName, key.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The answer when no audience has the name.
    /// </summary>
    /// <param name="key">The name given.</param>
    /// <returns>The answer.</returns>
    protected static string NoAudience(string key)
        => key is null
            ? "Nothing was done: give the audience's name in audience."
            : $"Nothing was done: no audience has the name '{key}'. Use listUserAudiences to find it.";

    /// <summary>
    /// Describes the rules of an audience, with the text of each value the rule source offers.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="definition">The audience.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rules.</returns>
    protected static async Task<List<object>> DescribeRulesAsync(IServiceProvider services, UserAudienceDefinition definition, CancellationToken cancellationToken)
    {
        var sources = services.GetServices<IUserAudienceRuleSource>().ToList();
        var rules = new List<object>();

        foreach (var rule in definition.Rules ?? [])
        {
            var source = sources.FirstOrDefault(candidate => candidate.Name == rule.Source);
            var options = source is null ? [] : await source.GetOptionsAsync(cancellationToken);

            rules.Add(new
            {
                source = rule.Source,
                sourceName = source?.DisplayName.Value,
                values = (rule.Values ?? []).Select(value => new
                {
                    value,
                    text = options.FirstOrDefault(option => option.Value == value)?.Text,
                }).ToList(),
                number = rule.Number,
                numberMeans = source?.NumberLabel?.Value,
                available = source is not null,
            });
        }

        return rules;
    }
}

/// <summary>
/// Lists the audiences, as the Audiences page does, and says whether each was made in the admin or comes from code;
/// with a name, returns that audience's join (All or Any) and rules.
/// </summary>
internal sealed class ListUserAudiencesTool : UserAudienceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listUserAudiences";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "query": { "type": "string", "description": "A part of an audience's name to find. Leave it out for every audience." },
        "audience": { "type": "string", "description": "One audience's technical name or name: returns its description, join and rules." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the user audiences (groups of people chosen by rules, such as roles, teams, cohorts or hire date) and whether each was made in the admin or comes from a module's code. With audience, returns that audience's join (All or Any) and its rules with their values.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var audienceService = services.GetRequiredService<IUserAudienceService>();
        var key = ReadString(arguments, "audience");

        if (key is not null)
        {
            if (await FindAudienceAsync(services, key, cancellationToken) is not { } audience)
            {
                return NoAudience(key);
            }

            if (!audience.IsDefined)
            {
                return Json(new
                {
                    name = audience.Name,
                    displayName = audience.DisplayName,
                    madeIn = "code",
                    note = "A module defines this audience from roles in its code: its people can be listed and checked, but it has no rules to change and can't be deleted.",
                });
            }

            var definition = await audienceService.FindDefinitionAsync(audience.Name, cancellationToken);

            return Json(new
            {
                name = definition.Name,
                displayName = definition.DisplayName,
                description = definition.Description,
                madeIn = "admin",
                join = definition.Join.ToString(),
                rules = await DescribeRulesAsync(services, definition, cancellationToken),
                note = UntrustedNote,
            });
        }

        var query = ReadString(arguments, "query");
        var items = new List<object>();

        foreach (var audience in await audienceService.ListAsync(cancellationToken))
        {
            if (query is not null
                && audience.DisplayName?.Contains(query, StringComparison.OrdinalIgnoreCase) != true
                && audience.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) != true)
            {
                continue;
            }

            var definition = audience.IsDefined ? await audienceService.FindDefinitionAsync(audience.Name, cancellationToken) : null;

            items.Add(new
            {
                name = audience.Name,
                displayName = audience.DisplayName,
                description = definition?.Description,
                madeIn = audience.IsDefined ? "admin" : "code",
                join = definition?.Join.ToString(),
                ruleCount = definition?.Rules.Count,
            });
        }

        return Json(new { total = items.Count, audiences = items, note = UntrustedNote });
    }
}

/// <summary>
/// Lists the audience rule sources the modules register (Role, Team, CohortMember, SkillHolder, StaffHireDate...) with
/// the values each accepts and what its number means, which <see cref="SaveUserAudienceTool"/> needs.
/// </summary>
internal sealed class ListAudienceRuleOptionsTool : UserAudienceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listAudienceRuleOptions";

    /// <summary>
    /// The most values listed for one source.
    /// </summary>
    public const int MaxValues = 200;

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "source": { "type": "string", "description": "Only this rule source, by its name (such as Role or CohortMember). Leave it out for every source." },
        "search": { "type": "string", "description": "Only the values whose text or value holds this." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the kinds of audience rule this site has (such as Role, Team, CohortMember, SkillHolder, CertificationHolder, StaffHireDate, StaffEmploymentType, CourseLearner), the values each accepts with their ids, and what a rule's number means. Use it before saveUserAudience.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var sourceName = ReadString(arguments, "source");
        var search = ReadString(arguments, "search");
        var sources = services.GetServices<IUserAudienceRuleSource>()
            .Where(source => sourceName is null || string.Equals(source.Name, sourceName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(source => source.DisplayName.Value, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        if (sources.Count == 0)
        {
            return sourceName is null
                ? "No audience rule source is available on this site."
                : $"No audience rule source is named '{sourceName}'. Leave source out to list them all.";
        }

        var items = new List<object>();

        foreach (var source in sources)
        {
            var options = (await source.GetOptionsAsync(cancellationToken))
                .Where(option => search is null
                    || option.Text?.Contains(search, StringComparison.OrdinalIgnoreCase) == true
                    || option.Value?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)
                .ToList();

            items.Add(new
            {
                source = source.Name,
                name = source.DisplayName.Value,
                numberMeans = source.NumberLabel?.Value,
                takesValues = options.Count > 0 || search is not null,
                values = options.Take(MaxValues).Select(option => new { value = option.Value, text = option.Text }).ToList(),
                truncated = options.Count > MaxValues,
            });
        }

        return Json(new
        {
            sources = items,
            note = "A rule's values are the value ids listed here; a person matches a rule when they match any of its values. A source with no values uses only its number.",
        });
    }
}

/// <summary>
/// Creates or changes an audience an administrator defines through <see cref="UserAudienceEditor"/>, which applies the
/// audience editor's rules: a new audience takes a technical name no other has and needs a name people see, every
/// audience needs a rule, and each rule a source the site has. Each value is checked against the values its source
/// offers, and a value given by its text is turned into its id, so a rule never names something that does not exist.
/// </summary>
internal sealed class SaveUserAudienceTool : UserAudienceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveUserAudience";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The technical name: letters, digits, dots, dashes and underscores. An existing audience's name changes it; a new one creates it." },
        "displayName": { "type": "string", "description": "The name people see. Required when creating." },
        "description": { "type": "string", "description": "A description; an empty text clears it." },
        "join": { "type": "string", "enum": ["All", "Any"], "description": "All: a person must match every rule. Any: one rule is enough. Defaults to All for a new audience." },
        "rules": {
          "type": "array",
          "description": "Every rule of the audience; replaces the rules it had. Required when creating.",
          "items": {
            "type": "object",
            "properties": {
              "source": { "type": "string", "description": "The rule source, from listAudienceRuleOptions, such as Role." },
              "values": { "type": "array", "items": { "type": "string" }, "description": "The value ids (or their exact texts) from listAudienceRuleOptions; a person matches any of them." },
              "number": { "type": "integer", "description": "The number the source asks for, such as days since hire (see numberMeans)." }
            },
            "required": ["source"],
            "additionalProperties": false
          }
        }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes a user audience defined in the admin: its name, display name, description, whether people must match All or Any rule, and its rules (source, values, number) from listAudienceRuleOptions. Fields left out keep their values; rules given replace all rules. Features that target the audience, such as required learning, follow the change.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var name = ReadString(arguments, "name");

        if (name is null)
        {
            return "Nothing was saved: give the audience's technical name in name.";
        }

        var audienceService = services.GetRequiredService<IUserAudienceService>();

        if (await FindAudienceAsync(services, name, cancellationToken) is { IsDefined: false })
        {
            return $"Nothing was saved: a module defines the audience '{name}' in its code; it can't be changed here. Give another technical name to create an audience of your own.";
        }

        var existing = await audienceService.FindDefinitionAsync(name, cancellationToken);
        var errors = new List<string>();
        var join = existing?.Join ?? UserAudienceJoin.All;

        if (ReadString(arguments, "join") is { } joinText && !Enum.TryParse(joinText, ignoreCase: true, out join))
        {
            errors.Add($"join must be All or Any, not '{joinText}'.");
        }

        var rules = existing?.Rules.Select(rule => new UserAudienceRule { Source = rule.Source, Values = [.. rule.Values ?? []], Number = rule.Number }).ToList() ?? [];

        if (HasArgument(arguments, "rules"))
        {
            rules = await ReadRulesAsync(arguments, services, errors, cancellationToken);
        }
        else if (existing is null)
        {
            errors.Add("Give the rules of a new audience: use listAudienceRuleOptions for the sources and their values.");
        }

        if (errors.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", errors);
        }

        var definition = new UserAudienceDefinition
        {
            Name = existing?.Name ?? name,
            DisplayName = HasArgument(arguments, "displayName") ? ReadString(arguments, "displayName") : existing?.DisplayName,
            Description = HasArgument(arguments, "description") ? ReadString(arguments, "description") : existing?.Description,
            Join = join,
            Rules = rules,
        };

        var refused = await services.GetRequiredService<UserAudienceEditor>().SaveAsync(definition, isNew: existing is null, cancellationToken);

        if (refused.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", refused);
        }

        var (count, _) = await audienceService.GetMembersAsync(definition.Name, 0, 0, cancellationToken);

        return Json(new
        {
            saved = existing is null ? "created" : "updated",
            name = definition.Name,
            displayName = definition.DisplayName,
            description = definition.Description,
            join = definition.Join.ToString(),
            rules = await DescribeRulesAsync(services, definition, cancellationToken),
            memberCount = count,
            note = UntrustedNote,
        });
    }

    private static async Task<List<UserAudienceRule>> ReadRulesAsync(AIFunctionArguments arguments, IServiceProvider services, List<string> errors, CancellationToken cancellationToken)
    {
        var rules = new List<UserAudienceRule>();

        if (!arguments.TryGetValue("rules", out var value) || value is not JsonElement { ValueKind: JsonValueKind.Array } array)
        {
            errors.Add("rules must be a list of objects with source, values and number.");

            return rules;
        }

        var sources = services.GetServices<IUserAudienceRuleSource>().ToList();

        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("source", out var sourceElement)
                || sourceElement.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(sourceElement.GetString()))
            {
                errors.Add("Each rule needs a source.");

                continue;
            }

            var sourceName = sourceElement.GetString().Trim();
            var source = sources.FirstOrDefault(candidate => string.Equals(candidate.Name, sourceName, StringComparison.OrdinalIgnoreCase));

            if (source is null)
            {
                errors.Add($"The rule source '{sourceName}' is not available; use listAudienceRuleOptions.");

                continue;
            }

            int? number = null;

            if (item.TryGetProperty("number", out var numberElement) && numberElement.ValueKind != JsonValueKind.Null)
            {
                if (numberElement.ValueKind == JsonValueKind.Number && numberElement.TryGetInt32(out var whole))
                {
                    number = whole;
                }
                else
                {
                    errors.Add($"The {source.Name} rule's number must be a whole number.");

                    continue;
                }
            }

            var given = item.TryGetProperty("values", out var valuesElement) ? ToList(valuesElement) ?? [] : [];
            var values = await ResolveValuesAsync(services, source, given, errors, cancellationToken);

            rules.Add(new UserAudienceRule { Source = source.Name, Values = values, Number = number });
        }

        return rules;
    }

    // A value is the id the source offers; its exact text is turned into that id. The cohort rule's options are capped,
    // so a cohort is also found by its id or name through the cohort service.
    private static async Task<List<string>> ResolveValuesAsync(IServiceProvider services, IUserAudienceRuleSource source, List<string> given, List<string> errors, CancellationToken cancellationToken)
    {
        var values = new List<string>();

        if (given.Count == 0)
        {
            return values;
        }

        var options = await source.GetOptionsAsync(cancellationToken);
        var cohorts = source.Name == CohortUserAudienceRuleSource.SourceName ? services.GetService<ICohortService>() : null;

        foreach (var value in given)
        {
            var option = options.FirstOrDefault(candidate => string.Equals(candidate.Value, value, StringComparison.Ordinal))
                ?? options.FirstOrDefault(candidate => string.Equals(candidate.Text, value, StringComparison.OrdinalIgnoreCase))
                ?? options.FirstOrDefault(candidate => string.Equals(candidate.Value, value, StringComparison.OrdinalIgnoreCase));

            if (option is not null)
            {
                values.Add(option.Value);

                continue;
            }

            if (cohorts is not null && (await cohorts.FindByIdAsync(value, cancellationToken) ?? await cohorts.FindByNameAsync(value, cancellationToken)) is { } cohort)
            {
                values.Add(cohort.CohortId);

                continue;
            }

            if (options.Count == 0 && cohorts is null)
            {
                // A source that offers no values takes what it is given, as the editor's free text does.
                values.Add(value);

                continue;
            }

            errors.Add($"'{value}' is not a value of the {source.Name} rule; use listAudienceRuleOptions with source {source.Name}.");
        }

        return values;
    }
}

/// <summary>
/// Deletes an audience an administrator defined through <see cref="UserAudienceEditor.DeleteAsync"/>, which refuses an
/// audience something uses (such as required learning), as the Audiences page's Delete does.
/// </summary>
internal sealed class DeleteUserAudienceTool : UserAudienceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteUserAudience";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "audience": { "type": "string", "description": "The audience's technical name or name." }
      },
      "required": ["audience"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a user audience defined in the admin. It is refused while something uses it, such as a required learning rule, and for an audience a module defines in its code; the answer says why. It cannot be undone.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var key = ReadString(arguments, "audience");

        if (await FindAudienceAsync(services, key, cancellationToken) is not { } audience)
        {
            return NoAudience(key);
        }

        if (!audience.IsDefined)
        {
            return $"Nothing was deleted: a module defines the audience '{audience.DisplayName}' in its code.";
        }

        var deletion = await services.GetRequiredService<UserAudienceEditor>().DeleteAsync(audience.Name, cancellationToken);

        if (deletion.Uses.Count > 0)
        {
            return $"Nothing was deleted: the audience is used by {string.Join(", ", deletion.Uses)}. Change those first.";
        }

        if (!deletion.Deleted)
        {
            return NoAudience(key);
        }

        return Json(new { deleted = true, name = audience.Name, displayName = audience.DisplayName });
    }
}

/// <summary>
/// Previews who is in an audience now, with paging, as the audience's Members page does, so its rules can be checked
/// before other features target it.
/// </summary>
internal sealed class ListAudienceMembersTool : UserAudienceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listAudienceMembers";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "audience": { "type": "string", "description": "The audience's technical name or name." },
        "skip": { "type": "integer", "minimum": 0, "description": "How many people to skip, for the next page." },
        "take": { "type": "integer", "minimum": 1, "maximum": 100, "description": "How many people to return, at most 100. Defaults to 20." }
      },
      "required": ["audience"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Previews who is in a user audience now (user id, user name, name, e-mail), with the total and paging. Works for audiences made in the admin and the ones modules define.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var key = ReadString(arguments, "audience");

        if (await FindAudienceAsync(services, key, cancellationToken) is not { } audience)
        {
            return NoAudience(key);
        }

        var (skip, take) = ReadPage(arguments);
        var (total, userIds) = await services.GetRequiredService<IUserAudienceService>().GetMembersAsync(audience.Name, skip, take, cancellationToken);
        var people = new List<PersonFields>();

        foreach (var userId in userIds)
        {
            people.Add(await DescribePersonAsync(services, userId, cancellationToken));
        }

        return Json(new
        {
            audience = new { name = audience.Name, displayName = audience.DisplayName, madeIn = audience.IsDefined ? "admin" : "code" },
            total,
            skip,
            members = people,
            more = skip + people.Count < total,
            note = UntrustedNote,
        });
    }
}

/// <summary>
/// Tells whether one user is in an audience, and for an audience made in the admin which of its rules the user
/// matches, so "why is Jane getting this course?" has an answer.
/// </summary>
internal sealed class CheckAudienceMembershipTool : UserAudienceAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "checkAudienceMembership";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "audience": { "type": "string", "description": "The audience's technical name or name." },
        "user": { "type": "string", "description": "The user's id, user name or e-mail." }
      },
      "required": ["audience", "user"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Tells whether one user is in a user audience and, for an audience made in the admin, which of its rules the user matches, to explain why someone gets (or doesn't get) what targets the audience, such as a required course.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var key = ReadString(arguments, "audience");

        if (await FindAudienceAsync(services, key, cancellationToken) is not { } audience)
        {
            return NoAudience(key);
        }

        var userKey = ReadString(arguments, "user");

        if (await FindPersonAsync(services, userKey) is not { } found)
        {
            return userKey is null
                ? "Nothing was checked: give the user's id, user name or e-mail in user."
                : $"Nothing was checked: no user has the id, user name or e-mail '{userKey}'.";
        }

        var audienceService = services.GetRequiredService<IUserAudienceService>();
        var isMember = await audienceService.IsMemberAsync(audience.Name, found.UserId, cancellationToken);
        var person = await DescribePersonAsync(services, found.UserId, found.User, cancellationToken);
        var definition = audience.IsDefined ? await audienceService.FindDefinitionAsync(audience.Name, cancellationToken) : null;
        List<object> rules = null;

        if (definition is not null)
        {
            var sources = services.GetServices<IUserAudienceRuleSource>().ToList();
            var described = await DescribeRulesAsync(services, definition, cancellationToken);

            rules = [];

            for (var index = 0; index < definition.Rules.Count; index++)
            {
                var rule = definition.Rules[index];
                var source = sources.FirstOrDefault(candidate => candidate.Name == rule.Source);

                rules.Add(new
                {
                    rule = described[index],
                    matches = source is not null && await source.IsMatchAsync(rule, found.UserId, cancellationToken),
                });
            }
        }

        return Json(new
        {
            audience = new { name = audience.Name, displayName = audience.DisplayName, madeIn = audience.IsDefined ? "admin" : "code", join = definition?.Join.ToString() },
            user = person,
            isMember,
            rules,
            explanation = definition is null
                ? "A module defines this audience from roles in its code; membership follows those roles."
                : definition.Join == UserAudienceJoin.All
                    ? "A person is in the audience when they match every rule."
                    : "A person is in the audience when they match any one rule.",
            note = UntrustedNote,
        });
    }
}
