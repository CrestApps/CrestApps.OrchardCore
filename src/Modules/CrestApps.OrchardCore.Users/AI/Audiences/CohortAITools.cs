using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Users.Core.Cohorts;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Users.AI.Audiences;

/// <summary>
/// Lists cohorts with search and member counts, as the Cohorts page does, or the cohorts one user is in.
/// </summary>
internal sealed class ListCohortsTool : CohortAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listCohorts";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "query": { "type": "string", "description": "A part of a cohort's name to find. Leave it out for every cohort." },
        "user": { "type": "string", "description": "A user's id, user name or e-mail: lists the cohorts that user is in instead." },
        "skip": { "type": "integer", "minimum": 0, "description": "How many cohorts to skip, for the next page." },
        "take": { "type": "integer", "minimum": 1, "maximum": 100, "description": "How many cohorts to return, at most 100. Defaults to 20." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists cohorts (named groups of people added by hand) by name with their member counts, or, with user, the cohorts one user is in. Returns each cohort's id, which the other cohort tools take.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var cohortService = services.GetRequiredService<ICohortService>();
        var (skip, take) = ReadPage(arguments);
        var userKey = ReadString(arguments, "user");
        IReadOnlyList<Cohort> page;
        int total;
        object person = null;

        if (userKey is not null)
        {
            var found = await FindPersonAsync(services, userKey);

            if (found is null)
            {
                return $"Nothing was listed: no user has the id, user name or e-mail '{userKey}'.";
            }

            var all = await cohortService.ListForUserAsync(found.UserId, cancellationToken);
            var query = ReadString(arguments, "query");
            var matching = query is null ? all : [.. all.Where(cohort => cohort.Name?.Contains(query, StringComparison.OrdinalIgnoreCase) == true)];

            total = matching.Count;
            page = [.. matching.Skip(skip).Take(take)];
            person = await DescribePersonAsync(services, found.UserId, found.User, cancellationToken);
        }
        else
        {
            (total, page) = await cohortService.PageAsync(ReadString(arguments, "query"), skip, take, cancellationToken);
        }

        var cohorts = new List<object>();

        foreach (var cohort in page)
        {
            cohorts.Add(await DescribeCohortAsync(services, cohort, cancellationToken));
        }

        return Json(new
        {
            user = person,
            total,
            skip,
            cohorts,
            more = skip + cohorts.Count < total,
            note = UntrustedNote,
        });
    }
}

/// <summary>
/// Lists the people in a cohort, the most recently added first, with when and by whom each was added, as the cohort's
/// Members page does.
/// </summary>
internal sealed class ListCohortMembersTool : CohortAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listCohortMembers";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "cohort": { "type": "string", "description": "The cohort's id or exact name." },
        "skip": { "type": "integer", "minimum": 0, "description": "How many people to skip, for the next page." },
        "take": { "type": "integer", "minimum": 1, "maximum": 100, "description": "How many people to return, at most 100. Defaults to 20." }
      },
      "required": ["cohort"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the people in a cohort, the most recently added first: user id, user name, name, e-mail, and when and by whom each was added.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var key = ReadString(arguments, "cohort");

        if (await FindCohortAsync(services, key, cancellationToken) is not { } cohort)
        {
            return NoCohort(key);
        }

        var (skip, take) = ReadPage(arguments);
        var (total, members) = await services.GetRequiredService<ICohortService>().PageMembersAsync(cohort.CohortId, skip, take, cancellationToken);
        var userManager = services.GetRequiredService<UserManager<IUser>>();
        var people = new List<object>();

        foreach (var member in members)
        {
            var person = await DescribePersonAsync(services, member.UserId, cancellationToken);

            people.Add(new
            {
                person.UserId,
                person.UserName,
                person.DisplayName,
                person.Email,
                added = await ToLocalAsync(services, member.AddedUtc),
                addedBy = await AddedByAsync(userManager, member.AddedBy),
            });
        }

        return Json(new
        {
            cohort = new { id = cohort.CohortId, name = cohort.Name },
            total,
            skip,
            members = people,
            more = skip + people.Count < total,
            note = UntrustedNote,
        });
    }

    // Who added a person is a user id, or the name of a process such as a recipe.
    private static async Task<string> AddedByAsync(UserManager<IUser> userManager, string addedBy)
    {
        if (string.IsNullOrEmpty(addedBy))
        {
            return null;
        }

        return await userManager.FindByIdAsync(addedBy) is { } user ? user.UserName : addedBy;
    }
}

/// <summary>
/// Creates a cohort, or renames one and changes its description, through <see cref="ICohortService"/>, which refuses an
/// empty name and a name another cohort has, as the cohort editor does.
/// </summary>
internal sealed class SaveCohortTool : CohortAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveCohort";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "cohort": { "type": "string", "description": "The id or exact name of the cohort to change. Leave it out to create one." },
        "name": { "type": "string", "description": "The cohort's name, unique among cohorts. Required when creating." },
        "description": { "type": "string", "description": "A description; an empty text clears it. Left out, it stays as it is." }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates a cohort, or renames one and changes its description. A cohort starts empty: add its people with addCohortMembers.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var cohortService = services.GetRequiredService<ICohortService>();
        var key = ReadString(arguments, "cohort");
        Cohort existing = null;

        if (key is not null && (existing = await FindCohortAsync(services, key, cancellationToken)) is null)
        {
            return $"Nothing was saved: no cohort has the id or name '{key}'. Leave cohort out to create one.";
        }

        var name = ReadString(arguments, "name") ?? existing?.Name;
        var description = HasArgument(arguments, "description") ? ReadString(arguments, "description") : existing?.Description;

        var result = existing is null
            ? await cohortService.CreateAsync(name, description, cancellationToken: cancellationToken)
            : await cohortService.UpdateAsync(existing.CohortId, name, description, cancellationToken);

        if (!result.Succeeded)
        {
            return "Nothing was saved: " + string.Join(" ", result.Errors);
        }

        return Json(new
        {
            saved = existing is null ? "created" : "updated",
            cohort = await DescribeCohortAsync(services, result.Cohort, cancellationToken),
        });
    }
}

/// <summary>
/// Adds people to a cohort by user name or e-mail (or user id), as the Members page's "add people" box does. The
/// cohort's observers hear only the people who joined now, so Learning enrolls them in the courses linked to it.
/// </summary>
internal sealed class AddCohortMembersTool : CohortAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "addCohortMembers";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "cohort": { "type": "string", "description": "The cohort's id or exact name." },
        "people": { "type": "array", "items": { "type": "string" }, "description": "The people to add, each by user name or e-mail (a user id also works), up to 2000." }
      },
      "required": ["cohort", "people"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds people to a cohort by user name or e-mail. People already in it are left as they are, and names no user has are listed back. Features linked to the cohort act on the people who joined, such as Learning enrolling them in the cohort's courses.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var key = ReadString(arguments, "cohort");

        if (await FindCohortAsync(services, key, cancellationToken) is not { } cohort)
        {
            return NoCohort(key);
        }

        var names = CohortPeople.Distinct(ReadList(arguments, "people"));

        if (names.Length == 0)
        {
            return "Nothing was added: give the people to add in people, by user name or e-mail.";
        }

        if (names.Length > CohortPeople.MaxPerChange)
        {
            return $"Nothing was added: add at most {CohortPeople.MaxPerChange} people at once.";
        }

        var match = await CohortPeople.FindAsync(services.GetRequiredService<UserManager<IUser>>(), names, matchIds: true);
        var added = await services.GetRequiredService<ICohortService>().AddMembersAsync(
            cohort.CohortId,
            match.Found.Select(person => person.UserId),
            caller.FindFirstValue(ClaimTypes.NameIdentifier),
            cancellationToken);
        var joined = added.ToHashSet(StringComparer.Ordinal);

        return Json(new
        {
            cohort = new { id = cohort.CohortId, name = cohort.Name },
            added = match.Found.Where(person => joined.Contains(person.UserId)).Select(person => person.Given).ToList(),
            alreadyMembers = match.Found.Where(person => !joined.Contains(person.UserId)).Select(person => person.Given).ToList(),
            unknown = match.Unknown,
            message = match.Unknown.Count > 0
                ? $"{added.Count} added. No user has the name or e-mail {string.Join(", ", match.Unknown.Take(20))}."
                : $"{added.Count} added.",
        });
    }
}

/// <summary>
/// Removes people from a cohort, as the Members page's Remove button does, for one person or many.
/// </summary>
internal sealed class RemoveCohortMembersTool : CohortAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "removeCohortMembers";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "cohort": { "type": "string", "description": "The cohort's id or exact name." },
        "people": { "type": "array", "items": { "type": "string" }, "description": "The people to remove, each by user id (from listCohortMembers), user name or e-mail, up to 2000." }
      },
      "required": ["cohort", "people"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Removes people from a cohort by user id, user name or e-mail. People not in it are listed back. Features linked to the cohort act on the people who left.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var key = ReadString(arguments, "cohort");

        if (await FindCohortAsync(services, key, cancellationToken) is not { } cohort)
        {
            return NoCohort(key);
        }

        var names = CohortPeople.Distinct(ReadList(arguments, "people"));

        if (names.Length == 0)
        {
            return "Nothing was removed: give the people to remove in people.";
        }

        if (names.Length > CohortPeople.MaxPerChange)
        {
            return $"Nothing was removed: remove at most {CohortPeople.MaxPerChange} people at once.";
        }

        // A member whose user was deleted is still listed by id; it is removed by that id.
        var cohortService = services.GetRequiredService<ICohortService>();
        var match = await CohortPeople.FindAsync(services.GetRequiredService<UserManager<IUser>>(), names, matchIds: true);
        var people = match.Found.Select(person => (person.Given, person.UserId)).ToList();
        var unknown = new List<string>();

        foreach (var name in match.Unknown)
        {
            if (await cohortService.IsMemberAsync(cohort.CohortId, name, cancellationToken))
            {
                people.Add((name, name));
            }
            else
            {
                unknown.Add(name);
            }
        }

        var removed = (await cohortService.RemoveMembersAsync(
            cohort.CohortId,
            people.Select(person => person.UserId),
            caller.FindFirstValue(ClaimTypes.NameIdentifier),
            cancellationToken)).ToHashSet(StringComparer.Ordinal);

        return Json(new
        {
            cohort = new { id = cohort.CohortId, name = cohort.Name },
            removed = people.Where(person => removed.Contains(person.UserId)).Select(person => person.Given).ToList(),
            notMembers = people.Where(person => !removed.Contains(person.UserId)).Select(person => person.Given).ToList(),
            unknown,
            message = $"{removed.Count} removed.",
        });
    }
}

/// <summary>
/// Deletes a cohort and its members through <see cref="ICohortService.DeleteAsync"/>, which refuses a cohort something
/// uses (such as a course linked to it), as the Cohorts page's Delete does.
/// </summary>
internal sealed class DeleteCohortTool : CohortAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteCohort";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "cohort": { "type": "string", "description": "The cohort's id or exact name." }
      },
      "required": ["cohort"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a cohort and its member list. It is refused while something uses the cohort, such as a course linked to it or an audience rule; the answer says what. It cannot be undone.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> RunAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var key = ReadString(arguments, "cohort");

        if (await FindCohortAsync(services, key, cancellationToken) is not { } cohort)
        {
            return NoCohort(key);
        }

        var errors = await services.GetRequiredService<ICohortService>().DeleteAsync(cohort.CohortId, cancellationToken);

        if (errors.Count > 0)
        {
            return "Nothing was deleted: " + string.Join(" ", errors);
        }

        return Json(new
        {
            deleted = true,
            cohort = new { id = cohort.CohortId, name = cohort.Name },
        });
    }
}
