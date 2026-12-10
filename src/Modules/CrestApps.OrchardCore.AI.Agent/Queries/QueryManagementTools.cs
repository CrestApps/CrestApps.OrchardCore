using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Agent.Editors;
using CrestApps.OrchardCore.AI.Agent.Indexing;
using CrestApps.OrchardCore.AI.Agent.Search;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Indexing;
using OrchardCore.Indexing.Core;
using OrchardCore.Indexing.Models;
using OrchardCore.Queries;

// "Name" and "Description" here are recipe step JSON property names, not this tool's own Name and Description.
#pragma warning disable CA1507

namespace CrestApps.OrchardCore.AI.Agent.Queries;

/// <summary>
/// Creates or changes a saved query (SQL, Lucene or Elasticsearch) through the query manager, which hands the values to
/// the query source's handler, as the Queries admin page does. A SQL query also needs the permission to manage SQL
/// queries, because it can read any table.
/// </summary>
public sealed class SaveQueryTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveQuery";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The query's name. A name no query has creates one." },
        "source": { "type": "string", "description": "For a new query: Sql, Lucene or Elasticsearch (the sources listQueries shows)." },
        "index": { "type": "string", "description": "For Lucene and Elasticsearch: the index to search, from listIndexProfiles." },
        "template": { "type": "string", "description": "The query template: Liquid-rendered SQL, or the Lucene or Elasticsearch query JSON. Parameters are used as {{ name }}." },
        "schema": { "type": "string", "description": "The JSON schema of the query's parameters." },
        "returnContentItems": { "type": "boolean", "description": "Whether the query returns content items instead of documents or rows." }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes a saved query: source (Sql, Lucene or Elasticsearch), index, template, parameters schema and whether it returns content items. A SQL query needs the permission to manage SQL queries.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, QueryPermissions.ManageQueries))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("name", out var name) || string.IsNullOrWhiteSpace(name))
        {
            return "Nothing was saved: give the query's name.";
        }

        name = name.Trim();
        var queryManager = services.GetRequiredService<IQueryManager>();
        var query = await queryManager.GetQueryAsync(name);
        arguments.TryGetFirstString("source", out var source);

        if (query is not null && !string.IsNullOrWhiteSpace(source) && !string.Equals(source.Trim(), query.Source, StringComparison.OrdinalIgnoreCase))
        {
            return $"Nothing was saved: the query '{name}' runs on {query.Source}; its source can't change. Give another name for a new query.";
        }

        var sourceName = query?.Source ?? source?.Trim();

        if (string.IsNullOrEmpty(sourceName))
        {
            return "Nothing was saved: a new query needs its source, Sql, Lucene or Elasticsearch.";
        }

        // A SQL query reads any table of the site's database.
        if (QueryContent.IsSql(sourceName) && !await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageSqlQueries))
        {
            return "Nothing was saved: a SQL query needs the permission to manage SQL queries.";
        }

        var data = new JsonObject { ["Name"] = name };

        foreach (var (argument, key) in new[] { ("index", "Index"), ("template", "Template"), ("schema", "Schema") })
        {
            if (arguments.TryGetFirstString(argument, true, out var value))
            {
                data[key] = value;
            }
        }

        if (arguments.TryGetFirst<bool>("returnContentItems", out var returnContentItems))
        {
            data["ReturnContentItems"] = returnContentItems;
        }

        if (query is null && string.IsNullOrWhiteSpace(data["Template"]?.GetValue<string>()))
        {
            return "Nothing was saved: a new query needs its template.";
        }

        try
        {
            if (query is null)
            {
                query = await queryManager.NewAsync(sourceName, data);

                if (query is null)
                {
                    return $"Nothing was saved: there is no query source '{sourceName}' on this site. The sources are the ones listQueries shows.";
                }

                await queryManager.SaveAsync(query);
            }
            else
            {
                await queryManager.UpdateAsync(query, data);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            services.GetService<ILogger<SaveQueryTool>>()?.LogWarning(ex, "AI tool '{ToolName}' could not save the query '{QueryName}'.", TheName, name);

            return $"Nothing was saved: the query source refused the values ({ex.GetType().Name}). Check the template and the index.";
        }

        return AgentToolResults.Json(new
        {
            saved = true,
            query = QueryContent.Describe(query),
            note = $"Run it with runQuery; callers outside the admin need the permission 'Execute query {name}'.",
        });
    }
}

/// <summary>
/// Deletes a saved query, as the Delete action of the Queries admin page does.
/// </summary>
public sealed class DeleteQueryTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "deleteQuery";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": { "type": "string", "description": "The query's name, from listQueries." }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a saved query; pages, widgets and API callers that run it stop working. It cannot be undone.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, QueryPermissions.ManageQueries))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("name", out var name) || string.IsNullOrWhiteSpace(name))
        {
            return "Nothing was deleted: give the query's name. Use listQueries to find it.";
        }

        var queryManager = services.GetRequiredService<IQueryManager>();
        var query = await queryManager.GetQueryAsync(name.Trim());

        if (query is null)
        {
            return $"Nothing was deleted: there is no saved query named '{name.Trim()}'. Use listQueries to find it.";
        }

        if (QueryContent.IsSql(query.Source) && !await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ManageSqlQueries))
        {
            return "Nothing was deleted: a SQL query needs the permission to manage SQL queries.";
        }

        if (!await queryManager.DeleteQueryAsync(query.Name))
        {
            return "Nothing was deleted: the query manager refused. Delete it on the Queries page.";
        }

        return AgentToolResults.Json(new { deleted = true, name = query.Name, source = query.Source });
    }
}

/// <summary>
/// Runs an unsaved Lucene or Elasticsearch query against an index, as the admin query pages of those modules do,
/// without saving it. SQL is left out on purpose: a SQL query is saved first, with the permission for it.
/// </summary>
public sealed class RunAdHocQueryTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "runAdHocQuery";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "source": { "type": "string", "enum": ["Lucene", "Elasticsearch"], "description": "The search engine of the index." },
        "index": { "type": "string", "description": "The index, from listIndexProfiles." },
        "template": { "type": "string", "description": "The query JSON, as the admin query page of the engine takes it. Parameters are used as {{ name }}." },
        "parameters": { "type": "object", "description": "The values of the template's parameters." },
        "returnContentItems": { "type": "boolean", "description": "Whether to return content items instead of documents." },
        "page": { "type": "integer" },
        "pageSize": { "type": "integer" }
      },
      "required": ["source", "index", "template"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Runs an unsaved Lucene or Elasticsearch query against an index, as the admin query pages do, and returns the results. SQL is not run this way.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        // The admin query pages of Lucene and Elasticsearch are for the people who manage queries and indexes.
        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, QueryPermissions.ManageQueries) ||
            !await AgentToolAuthorization.IsAuthorizedAsync(services, IndexingPermissions.ManageIndexes))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("source", out var source);
        arguments.TryGetFirstString("index", out var index);
        arguments.TryGetFirstString("template", out var template);

        if (string.IsNullOrWhiteSpace(source) || QueryContent.IsSql(source.Trim()) ||
            !(string.Equals(source.Trim(), "Lucene", StringComparison.OrdinalIgnoreCase) || string.Equals(source.Trim(), "Elasticsearch", StringComparison.OrdinalIgnoreCase)))
        {
            return "Nothing was run: source must be Lucene or Elasticsearch. A SQL query is saved with saveQuery first and run with runQuery.";
        }

        if (string.IsNullOrWhiteSpace(index) || string.IsNullOrWhiteSpace(template))
        {
            return "Nothing was run: give the index and the template.";
        }

        if (!QueryResultRows.TryReadParameters(arguments, out var parameters))
        {
            return "Nothing was run: parameters must be a JSON object.";
        }

        var queryManager = services.GetRequiredService<IQueryManager>();
        var data = new JsonObject
        {
            ["Name"] = "ad-hoc",
            ["Index"] = index.Trim(),
            ["Template"] = template,
            ["ReturnContentItems"] = arguments.TryGetFirst<bool>("returnContentItems", out var returnContentItems) && returnContentItems,
        };

        IQueryResults results;

        try
        {
            var query = await queryManager.NewAsync(source.Trim(), data);

            if (query is null)
            {
                return $"Nothing was run: the {source.Trim()} query source is off on this site.";
            }

            results = await queryManager.ExecuteQueryAsync(query, parameters);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"The query failed: {ex.Message}";
        }

        var (page, pageSize) = AgentToolResults.ReadPaging(arguments);
        var rows = QueryResultRows.CreatePage(results?.Items, page, pageSize);

        return AgentToolResults.Json(new
        {
            source = source.Trim(),
            index = index.Trim(),
            matches = SearchQueryProviders.GetMatchCount(results),
            items = rows.Items,
            total = rows.Total,
            page,
            pageSize,
            truncated = rows.Truncated ? true : (bool?)null,
            notes = rows.GetNotes(),
        });
    }
}

/// <summary>
/// Restarts an index from the beginning without deleting it, as the Reset action of the Indexes admin page does: the
/// index manager forgets how far it got, and the synchronizing starts in the background.
/// </summary>
public sealed class ResetIndexProfileTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "resetIndexProfile";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "index": { "type": "string", "description": "The ID or name of the index profile, from listIndexProfiles." }
      },
      "required": ["index"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Restarts indexing of an index from the beginning without deleting the index; the indexing runs again in the background.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, IndexingPermissions.ManageIndexes))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("index", out var index);

        var manager = services.GetRequiredService<IIndexProfileManager>();
        var profile = string.IsNullOrWhiteSpace(index) ? null : await IndexProfileContent.FindAsync(manager, index);

        if (profile is null)
        {
            return $"Nothing was reset: there is no index profile with the ID or name '{index}'. Use listIndexProfiles to find it.";
        }

        await manager.ResetAsync(profile);
        await manager.UpdateAsync(profile);
        await manager.SynchronizeAsync(profile);

        return AgentToolResults.Json(new
        {
            reset = true,
            id = profile.Id,
            name = profile.Name,
            note = "The index starts over from the beginning in the background; search results fill in as it runs.",
        });
    }
}

/// <summary>
/// Reads or changes an index profile's provider settings by replaying its editor, as the Edit page of the Indexes
/// admin page does: the analyzer, the stored fields, and for AI data source, memory and document indexes the embedding
/// deployment. Without changes it returns the editor's sections, values and schema.
/// </summary>
public sealed class UpdateIndexProfileSettingsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "updateIndexProfileSettings";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "index": { "type": "string", "description": "The ID or name of the index profile, from listIndexProfiles." },
        "changes": { "type": "object", "description": "The fields to change, keyed by section and then by field, as this tool returns them without changes. Leave it out to read the editor." }
      },
      "required": ["index"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads or changes an index's provider settings by replaying its editor (analyzer, stored fields, embedding deployment of AI indexes). Without changes it returns the editor's sections, values and schema.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, IndexingPermissions.ManageIndexes))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        arguments.TryGetFirstString("index", out var index);

        var manager = services.GetRequiredService<IIndexProfileManager>();
        var profile = string.IsNullOrWhiteSpace(index) ? null : await IndexProfileContent.FindAsync(manager, index);

        if (profile is null)
        {
            return $"Nothing was changed: there is no index profile with the ID or name '{index}'. Use listIndexProfiles to find it.";
        }

        var editor = await DisplayEditorReplay.BuildAsync(services, profile, isNew: false);

        if (editor is null || editor.Sections.Count == 0)
        {
            return "Nothing was changed: the index's editor has no section you can see.";
        }

        if (!AgentToolArguments.TryReadJsonObject(arguments, "changes", out var changes) || changes is null || changes.Count == 0)
        {
            return AgentToolResults.Json(new
            {
                id = profile.Id,
                name = profile.Name,
                sections = DisplayEditorReplay.Describe(editor, withSchema: true),
                cannotChange = editor.Unsupported.Count > 0 ? editor.Unsupported : null,
                note = "Send changes keyed by section and then by field to change them.",
            });
        }

        var (problems, modelState) = await DisplayEditorReplay.ReplayAsync(services, profile, false, editor, changes, TheName);

        if (problems.Count > 0)
        {
            return $"Nothing was changed: {string.Join(" ", problems)}";
        }

        // As the Edit page: the profile's own rules, reported against the editor.
        var validation = await manager.ValidateAsync(profile);

        if (!validation.Succeeded)
        {
            foreach (var error in validation.Errors)
            {
                modelState.TryAddModelError(error.MemberNames.FirstOrDefault() ?? string.Empty, error.ErrorMessage);
            }
        }

        if (!modelState.IsValid)
        {
            return AgentToolResults.Json(new
            {
                saved = false,
                errors = DisplayEditorReplay.DescribeErrors(modelState),
                note = "Nothing was changed. Fix the fields named in the errors and try again.",
            });
        }

        await manager.UpdateAsync(profile);

        var after = await DisplayEditorReplay.BuildAsync(services, profile, isNew: false);

        return AgentToolResults.Json(new
        {
            saved = true,
            id = profile.Id,
            name = profile.Name,
            changed = after is null ? null : EditorReplay.GetChangedFields(editor, after),
            note = "A change to how the index stores or analyzes text applies to what is indexed from now on; rebuild the index to apply it to everything.",
        });
    }
}
