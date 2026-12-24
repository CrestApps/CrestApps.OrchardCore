using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Navigation;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using OrchardCore.Users.ViewModels;
using YesSql;

namespace CrestApps.OrchardCore.AI.Agent.Users;

/// <summary>
/// Searches users by user name, or by email when no user name matches, with the parser and the query service of the Users
/// admin page. It returns the fields listUsers returns and never the stored user, which holds the password hash and the
/// sign-in tokens.
/// </summary>
public sealed class SearchForUsersTool : AIFunction
{
    public const string TheName = "searchForUsers";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "term": {
          "type": "string",
          "description": "The text to find in the user name or, when no user name has it, in the email address."
        },
        "pageNumber": {
          "type": "integer",
          "description": "The page number of results to return.",
          "default": 1
        }
      },
      "required": [
        "term"
      ],
      "additionalProperties": false
    }

    """);

    public override string Name => TheName;

    public override string Description => "Search for users whose user name or email contains the given text, along with a way to paginate the results. It returns the id, user name, email, roles and status of each user.";

    public override JsonElement JsonSchema => _jsonSchema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var logger = arguments.Services.GetRequiredService<ILogger<SearchForUsersTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
        }

        var pagerOptions = arguments.Services.GetRequiredService<IOptions<PagerOptions>>().Value;

        if (!arguments.TryGetFirstString("term", out var term) || AdminListSearchText.AsPhrase(term) is not { } phrase)
        {
            logger.LogWarning("AI tool '{ToolName}' missing required argument '{ArgumentName}'.", Name, "term");

            return "Unable to find a term argument in the function arguments.";
        }

        var page = arguments.GetFirstValueOrDefault("pageNumber", 1);

        if (page < 1)
        {
            page = 1;
        }

        var startingIndex = (page - 1) * pagerOptions.PageSize;

        var query = await QueryAsync(arguments.Services, UsersAdminListFilterOptions.DefaultTermName, phrase);
        var usersCount = query is null
            ? 0
            : await query.CountAsync(cancellationToken);

        if (usersCount == 0)
        {
            query = await QueryAsync(arguments.Services, "email", $"email:{phrase}");
            usersCount = query is null
                ? 0
                : await query.CountAsync(cancellationToken);
        }

        IEnumerable<User> users = usersCount == 0
            ? []
            : await query
                .Skip(startingIndex)
                .Take(pagerOptions.PageSize)
                .ListAsync(cancellationToken);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", Name);
        }

        return AgentToolResults.Json(new
        {
            users = users.Select(UserToolProjection.Summarize),
            usersCount,
            totalPages = (int)Math.Ceiling((double)usersCount / pagerOptions.PageSize),
            pageSize = pagerOptions.PageSize,
        });
    }

    /// <summary>
    /// Runs one filter of the Users admin page. The query service runs the parsed filter only, so a text the parser did not
    /// keep would list every user; there is no query for it.
    /// </summary>
    private static async Task<IQuery<User>> QueryAsync(IServiceProvider services, string termName, string filterText)
    {
        var options = new UserIndexOptions
        {
            FilterResult = services.GetRequiredService<IUsersAdminListFilterParser>().Parse(filterText),
        };

        if (!options.FilterResult.Any(node => string.Equals(node.TermName, termName, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        options.FilterResult.MapTo(options);

        return await services.GetRequiredService<IUsersAdminListQueryService>().QueryAsync(options, new NullModelUpdater());
    }
}
