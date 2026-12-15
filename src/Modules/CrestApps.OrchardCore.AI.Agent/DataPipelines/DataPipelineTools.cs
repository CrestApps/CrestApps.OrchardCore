using System.Diagnostics;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.DataPipelines;
using OrchardCore.DataPipelines.Models;
using OrchardCore.DataPipelines.Services;
using OrchardCore.DataPipelines.Steps;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.DataPipelines;

/// <summary>
/// The base of the data pipeline tools: the caller needs the tool's Data Pipelines permission, as on the module's pages.
/// </summary>
public abstract class DataPipelineToolBase : AIFunction
{
    private JsonElement? _schema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema ??= JsonSerializer.Deserialize<JsonElement>(SchemaText);

    /// <summary>
    /// Gets the JSON schema of the tool's arguments.
    /// </summary>
    protected abstract string SchemaText { get; }

    /// <summary>
    /// Gets the permission the caller needs.
    /// </summary>
    protected abstract Permission Permission { get; }

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        if (!await AgentToolAuthorization.IsAuthorizedAsync(arguments.Services, Permission))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var manager = arguments.Services.GetService<DataPipelineManager>();

        if (manager is null)
        {
            return "Nothing was done: the Data Pipelines feature is off on this site.";
        }

        return await InvokeAsync(arguments, arguments.Services, manager, AgentToolAuthorization.GetCaller(arguments.Services), cancellationToken);
    }

    /// <summary>
    /// Runs the tool for an authorized caller.
    /// </summary>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken);

    /// <summary>
    /// Reads a text argument.
    /// </summary>
    protected static string Read(AIFunctionArguments arguments, string name)
        => arguments.TryGetFirstString(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;

    /// <summary>
    /// Finds the pipeline the "pipelineId" argument names, by id or name.
    /// </summary>
    protected static async Task<(DataPipeline Pipeline, string Refusal)> FindPipelineAsync(AIFunctionArguments arguments, DataPipelineManager manager, string nothing)
    {
        var idOrName = Read(arguments, "pipelineId");
        var pipeline = await DataPipelineToolSupport.FindAsync(manager, idOrName);

        return pipeline is null
            ? (null, $"Nothing was {nothing}: no data pipeline has the id or name '{idOrName}'. listDataPipelines lists them.")
            : (pipeline, null);
    }

    /// <summary>
    /// Converts a stored UTC time to the user's time zone.
    /// </summary>
    protected static Task<string> LocalAsync(IServiceProvider services, DateTime? utc)
        => AgentToolResults.ToLocalAsync(services.GetRequiredService<global::OrchardCore.Modules.ILocalClock>(), utc);
}

/// <summary>
/// Lists the data pipelines: whether each is published and enabled, and whether it has unpublished changes.
/// </summary>
public sealed class ListDataPipelinesTool : DataPipelineToolBase
{
    public const string TheName = "listDataPipelines";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the data pipelines with their id, name, description, whether they are enabled, their published version, whether they have unpublished changes, and the types of their steps.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "query": { "type": "string", "description": "Only the pipelines whose name contains this text." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ViewDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pipelines, total) = await manager.ListAsync(Read(arguments, "query"), 0, 100);
        var rows = new List<object>();

        foreach (var pipeline in pipelines)
        {
            rows.Add(new
            {
                id = pipeline.PipelineId,
                name = pipeline.Name,
                description = pipeline.Description,
                enabled = pipeline.IsEnabled,
                publishedVersion = pipeline.Published is null ? (int?)null : pipeline.PublishedVersionNumber,
                published = await LocalAsync(services, pipeline.PublishedUtc),
                publishedBy = pipeline.PublishedBy,
                hasUnpublishedChanges = pipeline.Draft is not null,
                stepTypes = pipeline.GetEditableDefinition().Steps.Select(step => step.Type).Distinct().ToArray(),
            });
        }

        return AgentToolResults.Json(new { pipelines = rows, total });
    }
}

/// <summary>
/// Reads a pipeline: its draft (or published definition), with the designer's checks, or one published version.
/// </summary>
public sealed class GetDataPipelineTool : DataPipelineToolBase
{
    public const string TheName = "getDataPipeline";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads a data pipeline: its steps with their settings and the connections between them, as the designer edits them (the draft, or the published definition when there is no draft), with the designer's checks (errors block publishing). Give versionId to read a published version instead. Passwords and keys are never shown.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pipelineId": { "type": "string", "description": "The pipeline's id or name." },
            "versionId": { "type": "string", "description": "Optional. A published version to read, from listDataPipelineVersions." }
          },
          "required": ["pipelineId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ViewDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pipeline, refusal) = await FindPipelineAsync(arguments, manager, "found");

        if (refusal is not null)
        {
            return refusal;
        }

        var versionId = Read(arguments, "versionId");
        DataPipelineDefinition definition;
        int? versionNumber = null;

        if (versionId is null)
        {
            definition = pipeline.GetEditableDefinition();
        }
        else
        {
            var version = await manager.GetVersionAsync(pipeline.PipelineId, versionId);

            if (version is null)
            {
                return $"Nothing was found: the pipeline has no version '{versionId}'. listDataPipelineVersions lists them.";
            }

            definition = version.Definition;
            versionNumber = version.Number;
        }

        var analysis = await DataPipelineToolSupport.AnalyzeAsync(services, definition, user, cancellationToken);

        return AgentToolResults.Json(new
        {
            id = pipeline.PipelineId,
            name = pipeline.Name,
            description = pipeline.Description,
            enabled = pipeline.IsEnabled,
            reading = versionNumber is null ? (pipeline.Draft is null ? "published definition" : "draft") : $"version {versionNumber}",
            publishedVersion = pipeline.Published is null ? (int?)null : pipeline.PublishedVersionNumber,
            hasUnpublishedChanges = pipeline.Draft is not null,
            draftChangedBy = pipeline.DraftModifiedBy,
            draftChanged = await LocalAsync(services, pipeline.DraftModifiedUtc),
            definition = DataPipelineToolSupport.ToJson(definition),
            canPublish = !analysis.HasErrors,
            issues = DataPipelineToolSupport.Issues(analysis.Issues),
            link = DataPipelineToolSupport.DesignerLink(services, pipeline.PipelineId),
        });
    }
}

/// <summary>
/// Creates a pipeline, or changes an existing pipeline's draft, name, description or whether it may run, as the designer
/// saves it. Runs never use the draft until it is published.
/// </summary>
public sealed class SaveDataPipelineDraftTool : DataPipelineToolBase
{
    public const string TheName = "saveDataPipelineDraft";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates a data pipeline (no pipelineId), or changes an existing one's draft (pipelineId): its steps and connections replace the draft's, and name, description and enabled change when given. Runs don't use the draft until publishDataPipeline publishes it. Returns the designer's checks: fix the errors, then preview and publish. A step keeps the passwords and keys already typed in the designer; never put secrets in the chat.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pipelineId": { "type": "string", "description": "Optional. The id or name of the pipeline to change. Leave it out to create one." },
            "name": { "type": "string", "description": "The pipeline's name; required to create one." },
            "description": { "type": "string" },
            "enabled": { "type": "boolean", "description": "Whether the pipeline may run once published. A new pipeline is enabled." },
            "steps": { "type": "array", "items": { "type": "object" }, "description": "The steps, in the shape getDataPipeline returns: StepId, Type (from listDataPipelineStepTypes), Title, X, Y and Properties, which holds the step's settings under its settings name (listDataPipelineStepTypes with stepType shows them). Leave out steps and connections to change only the name, description or enabled." },
            "connections": { "type": "array", "items": { "type": "object" }, "description": "The connections: SourceStepId, SourcePort, TargetStepId and TargetPort, with the ports listDataPipelineStepTypes names." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ManageDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var name = Read(arguments, "name");
        var hasSteps = AgentToolArguments.TryReadJsonArray(arguments, "steps", out var steps) && steps is not null;
        var hasConnections = AgentToolArguments.TryReadJsonArray(arguments, "connections", out var connections) && connections is not null;
        DataPipeline pipeline = null;

        if (Read(arguments, "pipelineId") is not null)
        {
            string refusal;
            (pipeline, refusal) = await FindPipelineAsync(arguments, manager, "saved");

            if (refusal is not null)
            {
                return refusal;
            }
        }
        else
        {
            if (name is null)
            {
                return "Nothing was saved: give the new pipeline a name.";
            }

            if (!hasSteps || steps.Count == 0)
            {
                return "Nothing was saved: give the new pipeline's steps, in the shape getDataPipeline returns.";
            }

            if ((await manager.ListAsync()).Any(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                return $"Nothing was saved: a pipeline named '{name}' already exists. Give its pipelineId to change it, or another name.";
            }
        }

        DataPipelineDefinition definition = null;

        if (hasSteps || hasConnections)
        {
            var current = pipeline?.GetEditableDefinition();
            var problems = new List<string>();

            var stepNodes = hasSteps ? steps : new JsonArray([.. (current?.Steps ?? []).Select(step => (JsonNode)DataPipelineToolSupport.ToJson(step))]);

            // Connections left out are kept, as far as both their steps are still there.
            var stepIds = stepNodes.OfType<JsonObject>().Select(step => DataPipelineToolSupport.Text(step, "StepId")).Where(id => id is not null).ToHashSet(StringComparer.Ordinal);
            var connectionNodes = hasConnections
                ? connections
                : new JsonArray([.. (current?.Connections ?? [])
                    .Where(connection => stepIds.Contains(connection.SourceStepId) && stepIds.Contains(connection.TargetStepId))
                    .Select(connection => (JsonNode)new JsonObject
                    {
                        ["SourceStepId"] = connection.SourceStepId,
                        ["SourcePort"] = connection.SourcePort,
                        ["TargetStepId"] = connection.TargetStepId,
                        ["TargetPort"] = connection.TargetPort,
                    })]);

            (definition, problems) = DataPipelineToolSupport.ReadDefinition(services, stepNodes, connectionNodes, current);

            if (problems.Count > 0)
            {
                return "Nothing was saved: " + string.Join(" ", problems);
            }
        }

        var description = arguments.TryGetFirstString("description", out var givenDescription) ? givenDescription?.Trim() : null;
        var created = pipeline is null;

        pipeline ??= await manager.CreateAsync(name, description, user, null);

        try
        {
            if (definition is not null)
            {
                await manager.SaveDraftAsync(pipeline, pipeline.Revision, draft =>
                {
                    draft.Steps = definition.Steps;
                    draft.Connections = definition.Connections;
                }, user);
            }

            if (!created && (name is not null || description is not null))
            {
                await manager.UpdateSettingsAsync(pipeline, name ?? pipeline.Name, description ?? pipeline.Description);
            }

            if (arguments.TryGetFirst<bool>("enabled", out var enabled) && enabled != pipeline.IsEnabled)
            {
                pipeline.IsEnabled = enabled;
                await manager.UpdateSettingsAsync(pipeline, pipeline.Name, pipeline.Description);
            }
        }
        catch (DataPipelineConflictException exception)
        {
            return $"Nothing more was saved: {exception.ModifiedBy} changed the pipeline in the designer meanwhile. Read it again with getDataPipeline, then save your change on top.";
        }

        var analysis = await DataPipelineToolSupport.AnalyzeAsync(services, pipeline.GetEditableDefinition(), user, cancellationToken);

        return AgentToolResults.Json(new
        {
            saved = true,
            created,
            id = pipeline.PipelineId,
            name = pipeline.Name,
            enabled = pipeline.IsEnabled,
            stepCount = pipeline.GetEditableDefinition().Steps.Count,
            canPublish = !analysis.HasErrors,
            issues = DataPipelineToolSupport.Issues(analysis.Issues),
            link = DataPipelineToolSupport.DesignerLink(services, pipeline.PipelineId),
            note = analysis.HasErrors
                ? "The draft is saved but has errors: fix them before publishing. Runs keep using the published version."
                : "The draft is saved. Preview a step with previewDataPipeline, then publish it with publishDataPipeline; runs keep using the published version until then.",
        });
    }
}

/// <summary>
/// Previews one step of a pipeline's draft as the designer's Data tab does: the steps it reads from run on a few rows,
/// with the user's own access, and destinations are never executed.
/// </summary>
public sealed class PreviewDataPipelineTool : DataPipelineToolBase
{
    public const string TheName = "previewDataPipeline";

    private const int DefaultRows = 10;
    private const int MaxRows = 50;

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Previews a step of a data pipeline's draft, as the designer's Data tab does: the steps before it run on a few rows of each source, with the user's own access, and it returns the fields and first rows the step produces (for a destination, what it would receive; destinations never run in a preview). Use it to check a draft works before publishing it.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pipelineId": { "type": "string", "description": "The pipeline's id or name." },
            "stepId": { "type": "string", "description": "The step to preview, from getDataPipeline." },
            "rows": { "type": "integer", "description": "Optional. How many rows of each output to return, 1 to 50 (10 by default)." }
          },
          "required": ["pipelineId", "stepId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ManageDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pipeline, refusal) = await FindPipelineAsync(arguments, manager, "previewed");

        if (refusal is not null)
        {
            return refusal;
        }

        var definition = pipeline.GetEditableDefinition();
        var step = definition.FindStep(Read(arguments, "stepId"));

        if (step is null)
        {
            return $"Nothing was previewed: the pipeline has no step '{Read(arguments, "stepId")}'. getDataPipeline lists its steps.";
        }

        var rows = arguments.TryGetFirst<int>("rows", out var asked) ? Math.Clamp(asked, 1, MaxRows) : DefaultRows;
        var shellOptions = services.GetRequiredService<IOptions<ShellOptions>>().Value;
        var directory = Path.Combine(
            shellOptions.ShellsApplicationDataPath,
            shellOptions.ShellsContainerName,
            services.GetRequiredService<ShellSettings>().Name,
            "DataPipelines",
            "Previews",
            IdGenerator.GenerateId());

        Directory.CreateDirectory(directory);

        try
        {
            // As the designer's preview: two minutes at most, sources read a few rows, and each step gets its own scope.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));

            var run = new DataPipelineRunContext
            {
                RunId = "preview",
                PipelineId = pipeline.PipelineId,
                PipelineName = pipeline.Name,
                User = user,
                Services = services,
                IsPreview = true,
                PreviewRowLimit = Math.Max(1, services.GetService<IOptions<DataPipelineOptions>>()?.Value.PreviewRowLimit ?? DataPipelineRunContext.DefaultPreviewRowLimit),
                TemporaryDirectory = directory,
                CancellationToken = timeout.Token,
                StepScope = (_, work) => ShellScope.UsingChildScopeAsync(scope => work(scope.ServiceProvider), true),
            };

            var stopwatch = Stopwatch.StartNew();
            var preview = await services.GetRequiredService<DataPipelineExecutor>().PreviewAsync(definition, step.StepId, run);

            return AgentToolResults.Json(new
            {
                stepId = step.StepId,
                type = step.Type,
                error = preview.Error,
                seconds = Math.Round(stopwatch.Elapsed.TotalSeconds, 1),
                ports = preview.Ports.Select(port => new
                {
                    name = port.Name,
                    kind = port.Kind.ToString(),
                    fields = port.Fields.Select(field => new { name = field.Name, label = field.DisplayName, type = field.Type.ToString() }).ToArray(),
                    rows = port.Rows.Take(rows).Select(row => ToRow(port.Fields, row)).ToArray(),
                    rowsShown = Math.Min(rows, port.Rows.Count),
                    moreRows = port.Truncated || port.Rows.Count > rows,
                    files = port.Files.Select(file => new { name = file.FileName, contentType = file.ContentType, bytes = file.Length, rows = file.RowCount }).ToArray(),
                }).ToArray(),
                issues = DataPipelineToolSupport.Issues(preview.Issues),
            });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return "The preview stopped after two minutes. Preview an earlier step, or add a filter or Keep first rows step to read less.";
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException exception)
            {
                var logger = services.GetService<ILogger<PreviewDataPipelineTool>>();

                if (logger?.IsEnabled(LogLevel.Debug) == true)
                {
                    logger.LogDebug(exception, "The data pipeline preview folder '{Directory}' could not be deleted.", directory);
                }
            }
        }
    }

    private static Dictionary<string, object> ToRow(IReadOnlyList<global::OrchardCore.DataSources.DataField> fields, object[] values)
    {
        var row = new Dictionary<string, object>(StringComparer.Ordinal);

        for (var i = 0; i < values.Length; i++)
        {
            var name = i < fields.Count ? fields[i].Name : $"field{i + 1}";

            row[name] = values[i] switch
            {
                DateTime date => date.ToString("o", CultureInfo.InvariantCulture),
                DateTimeOffset date => date.ToString("o", CultureInfo.InvariantCulture),
                _ => values[i],
            };
        }

        return row;
    }
}

/// <summary>
/// Publishes a pipeline's draft as a new version, as the designer's Publish button does: errors block it, and from then
/// on the pipeline's runs read and write data with the access of the person who published it.
/// </summary>
public sealed class PublishDataPipelineTool : DataPipelineToolBase
{
    public const string TheName = "publishDataPipeline";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Publishes a data pipeline's draft as a new version, as the designer's Publish button does. It refuses while the designer's checks report errors. From then on the pipeline's runs read and write data with the access of the signed-in user, who vouches for what it does: say so before publishing.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pipelineId": { "type": "string", "description": "The pipeline's id or name." }
          },
          "required": ["pipelineId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ManageDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pipeline, refusal) = await FindPipelineAsync(arguments, manager, "published");

        if (refusal is not null)
        {
            return refusal;
        }

        if (pipeline.Draft is null && pipeline.Published is not null)
        {
            return $"Nothing was published: the pipeline has no unpublished changes; version {pipeline.PublishedVersionNumber} is published.";
        }

        var analysis = await DataPipelineToolSupport.AnalyzeAsync(services, pipeline.GetEditableDefinition(), user, cancellationToken);

        if (analysis.HasErrors)
        {
            return AgentToolResults.Json(new
            {
                published = false,
                message = "Nothing was published: fix the errors of the pipeline first.",
                issues = DataPipelineToolSupport.Issues(analysis.Issues),
            });
        }

        var version = await manager.PublishAsync(pipeline, user);

        return AgentToolResults.Json(new
        {
            published = true,
            id = pipeline.PipelineId,
            name = pipeline.Name,
            version = version?.Number ?? pipeline.PublishedVersionNumber,
            enabled = pipeline.IsEnabled,
            issues = DataPipelineToolSupport.Issues(analysis.Issues),
            note = "Runs now use this version and read and write data with the publisher's access." + (pipeline.IsEnabled ? string.Empty : " The pipeline is disabled: enable it with saveDataPipelineDraft before it can run."),
        });
    }
}

/// <summary>
/// Discards a pipeline's unpublished changes, so its draft is the published definition again.
/// </summary>
public sealed class DiscardDataPipelineDraftTool : DataPipelineToolBase
{
    public const string TheName = "discardDataPipelineDraft";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Discards a data pipeline's unpublished changes, so the designer shows the published version again. The changes are lost. A pipeline never published has only its draft: delete it instead.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pipelineId": { "type": "string", "description": "The pipeline's id or name." }
          },
          "required": ["pipelineId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ManageDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pipeline, refusal) = await FindPipelineAsync(arguments, manager, "discarded");

        if (refusal is not null)
        {
            return refusal;
        }

        if (pipeline.Published is null)
        {
            return "Nothing was discarded: the pipeline was never published, so its draft is all it has. Delete it with deleteDataPipeline instead.";
        }

        if (pipeline.Draft is null)
        {
            return "Nothing was discarded: the pipeline has no unpublished changes.";
        }

        await manager.DiscardDraftAsync(pipeline);

        return $"The unpublished changes of '{pipeline.Name}' were discarded; its draft is version {pipeline.PublishedVersionNumber} again.";
    }
}

/// <summary>
/// Lists a pipeline's published versions, the most recent first.
/// </summary>
public sealed class ListDataPipelineVersionsTool : DataPipelineToolBase
{
    public const string TheName = "listDataPipelineVersions";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists a data pipeline's published versions, the most recent first, with who published each and when, and which one runs. getDataPipeline with a versionId reads one; restoreDataPipelineVersion copies one into the draft.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pipelineId": { "type": "string", "description": "The pipeline's id or name." }
          },
          "required": ["pipelineId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ViewDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pipeline, refusal) = await FindPipelineAsync(arguments, manager, "found");

        if (refusal is not null)
        {
            return refusal;
        }

        var versions = new List<object>();

        foreach (var version in await manager.ListVersionsAsync(pipeline.PipelineId))
        {
            versions.Add(new
            {
                versionId = version.VersionId,
                number = version.Number,
                published = await LocalAsync(services, version.PublishedUtc),
                publishedBy = version.PublishedBy,
                runs = version.VersionId == pipeline.PublishedVersionId,
                stepCount = version.Definition?.Steps?.Count ?? 0,
            });
        }

        return AgentToolResults.Json(new
        {
            id = pipeline.PipelineId,
            name = pipeline.Name,
            hasUnpublishedChanges = pipeline.Draft is not null,
            versions,
        });
    }
}

/// <summary>
/// Copies a published version into a pipeline's draft, as the designer's Restore does. It runs once published again.
/// </summary>
public sealed class RestoreDataPipelineVersionTool : DataPipelineToolBase
{
    public const string TheName = "restoreDataPipelineVersion";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Copies a published version of a data pipeline into its draft, replacing the unpublished changes, as the designer's Restore does. The pipeline runs it once it is published again with publishDataPipeline.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pipelineId": { "type": "string", "description": "The pipeline's id or name." },
            "versionId": { "type": "string", "description": "The version, from listDataPipelineVersions." }
          },
          "required": ["pipelineId", "versionId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ManageDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pipeline, refusal) = await FindPipelineAsync(arguments, manager, "restored");

        if (refusal is not null)
        {
            return refusal;
        }

        var version = await manager.GetVersionAsync(pipeline.PipelineId, Read(arguments, "versionId"));

        if (version is null)
        {
            return $"Nothing was restored: the pipeline has no version '{Read(arguments, "versionId")}'. listDataPipelineVersions lists them.";
        }

        try
        {
            await manager.RestoreAsync(pipeline, version, pipeline.Revision, user);
        }
        catch (DataPipelineConflictException exception)
        {
            return $"Nothing was restored: {exception.ModifiedBy} changed the pipeline in the designer meanwhile. Try again.";
        }

        var analysis = await DataPipelineToolSupport.AnalyzeAsync(services, pipeline.GetEditableDefinition(), user, cancellationToken);

        return AgentToolResults.Json(new
        {
            restored = true,
            version = version.Number,
            canPublish = !analysis.HasErrors,
            issues = DataPipelineToolSupport.Issues(analysis.Issues),
            note = $"Version {version.Number} is now the draft. Runs use it once it is published with publishDataPipeline.",
        });
    }
}

/// <summary>
/// Deletes a pipeline with its versions, runs and kept state, as the pipeline list's Delete does.
/// </summary>
public sealed class DeleteDataPipelineTool : DataPipelineToolBase
{
    public const string TheName = "deleteDataPipeline";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Deletes a data pipeline with all its versions, its run history and what it kept between runs. It can't be undone, and it refuses while a run of the pipeline is queued or running.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pipelineId": { "type": "string", "description": "The pipeline's id or name." }
          },
          "required": ["pipelineId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ManageDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pipeline, refusal) = await FindPipelineAsync(arguments, manager, "deleted");

        if (refusal is not null)
        {
            return refusal;
        }

        if (await services.GetRequiredService<DataPipelineRunManager>().HasActiveRunAsync(pipeline.PipelineId))
        {
            return $"Nothing was deleted: a run of '{pipeline.Name}' is queued or running. Cancel it with cancelDataPipelineRun or wait for it to end.";
        }

        await manager.DeleteAsync(pipeline);

        return $"The pipeline '{pipeline.Name}' was deleted, with its versions and run history.";
    }
}

/// <summary>
/// Queues a run of a pipeline's published version, as Run now does. Runs execute in the background. Orchard Core saves a
/// queued run, and starts it, once the current scope ends: in a chat, when the reply ends. So the run stays Queued for
/// the rest of the reply, and the tool tells the model to hand back its link instead of following it.
/// </summary>
public sealed class RunDataPipelineTool : DataPipelineToolBase
{
    public const string TheName = "runDataPipeline";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Runs the published version of a data pipeline now, as Run now does: the run is queued and executes in the background with the publisher's access, so its destinations save, upload, send or e-mail what it produces. Parameters reach the steps' {Parameter:name} placeholders. The run starts only once this reply ends, so it stays Queued until then: don't check or wait for it in this reply. Give the user its link; getDataPipelineRun reads how it went in a later message.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pipelineId": { "type": "string", "description": "The pipeline's id or name." },
            "parameters": { "type": "object", "description": "Optional. Values for the run, by name, such as { \"Since\": \"2026-12-01\" }.", "additionalProperties": { "type": "string" } }
          },
          "required": ["pipelineId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.RunDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (pipeline, refusal) = await FindPipelineAsync(arguments, manager, "run");

        if (refusal is not null)
        {
            return refusal;
        }

        if (pipeline.Published is null)
        {
            return "Nothing was run: publish the pipeline before running it.";
        }

        if (!pipeline.IsEnabled)
        {
            return "Nothing was run: the pipeline is disabled. Enable it with saveDataPipelineDraft first.";
        }

        var runManager = services.GetRequiredService<DataPipelineRunManager>();
        var request = new DataPipelineRunRequest
        {
            Trigger = DataPipelineRunRequest.ManualTrigger,
            TriggeredBy = user,
        };

        if (AgentToolArguments.TryReadJsonObject(arguments, "parameters", out var parameters) && parameters is not null)
        {
            foreach (var (key, value) in parameters)
            {
                if (!string.IsNullOrWhiteSpace(key))
                {
                    request.Parameters[key.Trim()] = value?.ToString() ?? string.Empty;
                }
            }
        }

        var waiting = await runManager.HasActiveRunAsync(pipeline.PipelineId);
        var run = await runManager.QueueAsync(pipeline, request);

        services.GetService<QueuedDataPipelineRuns>()?.Add(run.RunId);

        return AgentToolResults.Json(new
        {
            queued = true,
            runId = run.RunId,
            version = run.VersionNumber,
            status = run.Status.ToString(),
            link = DataPipelineToolSupport.RunLink(services, run.RunId),
            note = waiting
                ? "Another run of this pipeline is queued or running: this one starts after it, once this reply ends. Don't check it again in this reply: give the user the link as a Markdown link, such as [Open the run](link)."
                : "The run starts once this reply ends and stays Queued until then. Don't check it again in this reply: give the user the link as a Markdown link, such as [Open the run](link). getDataPipelineRun reads how it went in a later message.",
        });
    }
}

/// <summary>
/// Lists the most recent runs of one pipeline or of every pipeline.
/// </summary>
public sealed class ListDataPipelineRunsTool : DataPipelineToolBase
{
    public const string TheName = "listDataPipelineRuns";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the most recent runs of a data pipeline, or of every pipeline: status (Queued, Running, Succeeded, Failed, Cancelled), version, when it was queued, started and ended, who or what started it, and why it failed.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "pipelineId": { "type": "string", "description": "Optional. The pipeline's id or name; leave it out for every pipeline." },
            "status": { "type": "string", "enum": ["Queued", "Running", "Succeeded", "Failed", "Cancelled"], "description": "Optional. Only the runs with this status." },
            "count": { "type": "integer", "description": "Optional. How many runs, 1 to 50 (20 by default)." }
          },
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ViewDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var filter = new DataPipelineRunFilter();

        if (Read(arguments, "pipelineId") is not null)
        {
            var (pipeline, refusal) = await FindPipelineAsync(arguments, manager, "found");

            if (refusal is not null)
            {
                return refusal;
            }

            filter.PipelineId = pipeline.PipelineId;
        }

        if (Read(arguments, "status") is { } statusText)
        {
            if (!Enum.TryParse<DataPipelineRunStatus>(statusText, ignoreCase: true, out var status) || !Enum.IsDefined(status))
            {
                return "Nothing was found: the status is Queued, Running, Succeeded, Failed or Cancelled.";
            }

            filter.Status = status;
        }

        var count = arguments.TryGetFirst<int>("count", out var asked) ? Math.Clamp(asked, 1, 50) : 20;
        var (runs, total) = await services.GetRequiredService<DataPipelineRunManager>().ListAsync(filter, 0, count);
        var rows = new List<object>();

        foreach (var run in runs)
        {
            rows.Add(new
            {
                runId = run.RunId,
                pipelineId = run.PipelineId,
                pipeline = run.PipelineName,
                status = run.Status.ToString(),
                version = run.VersionNumber,
                queued = await LocalAsync(services, run.QueuedUtc),
                started = await LocalAsync(services, run.StartedUtc),
                ended = await LocalAsync(services, run.CompletedUtc),
                trigger = run.Trigger,
                triggeredBy = run.TriggeredBy,
                error = run.Error,
            });
        }

        var queuedHere = services.GetService<QueuedDataPipelineRuns>();

        return AgentToolResults.Json(new
        {
            runs = rows,
            total,
            note = runs.Any(run => queuedHere?.Contains(run.RunId) == true)
                ? "A run queued in this reply stays Queued until the reply ends: don't list the runs again to wait for it. Give the user its link and say they can ask how it went in a later message."
                : null,
        });
    }
}

/// <summary>
/// Reads one run: how each step went, what it delivered, and its last log messages.
/// </summary>
public sealed class GetDataPipelineRunTool : DataPipelineToolBase
{
    public const string TheName = "getDataPipelineRun";

    private const int LogEntries = 30;

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Reads a data pipeline run: its status and error, how each step went (rows and files in and out, warnings, error), what it delivered (saved files, uploads, e-mails, links), the parameters it got and its last log messages. A run queued earlier in this reply stays Queued until the reply ends: don't read it again to wait for it.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "runId": { "type": "string", "description": "The run's id, from runDataPipeline or listDataPipelineRuns." }
          },
          "required": ["runId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.ViewDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var runId = Read(arguments, "runId");

        // A run queued earlier in this reply only starts once the reply ends: refuse to read it, so the model hands
        // back its link instead of waiting for a run that can't start while it waits.
        if (services.GetService<QueuedDataPipelineRuns>()?.Contains(runId) == true)
        {
            return AgentToolResults.Json(new
            {
                runId,
                status = "Queued",
                link = DataPipelineToolSupport.RunLink(services, runId),
                note = "This run was queued in this reply and starts only once the reply ends, so how it went can't be read now. Stop following it: give the user the link as a Markdown link, such as [Open the run](link), and say they can ask how it went in a later message.",
            });
        }

        var run = await services.GetRequiredService<DataPipelineRunManager>().GetAsync(runId);

        if (run is null)
        {
            return $"Nothing was found: no data pipeline run has the id '{runId}'. listDataPipelineRuns lists them.";
        }

        var deliveries = new List<object>();

        foreach (var delivery in run.Deliveries)
        {
            deliveries.Add(new { stepId = delivery.StepId, description = delivery.Description, url = delivery.Url, delivered = await LocalAsync(services, delivery.DeliveredUtc) });
        }

        var log = new List<object>();

        foreach (var entry in run.Log.TakeLast(LogEntries))
        {
            log.Add(new { time = await LocalAsync(services, entry.Utc), level = entry.Level.ToString(), stepId = entry.StepId, message = entry.Message });
        }

        return AgentToolResults.Json(new
        {
            runId = run.RunId,
            pipelineId = run.PipelineId,
            pipeline = run.PipelineName,
            version = run.VersionNumber,
            status = run.Status.ToString(),
            cancelling = run.CancellationRequested && !run.IsCompleted,
            queued = await LocalAsync(services, run.QueuedUtc),
            started = await LocalAsync(services, run.StartedUtc),
            ended = await LocalAsync(services, run.CompletedUtc),
            trigger = run.Trigger,
            triggeredBy = run.TriggeredBy,
            parameters = run.Parameters,
            error = run.Error,
            failedStepId = run.FailedStepId,
            steps = run.Steps.Select(step => new
            {
                stepId = step.StepId,
                type = step.Type,
                title = step.Title,
                status = step.Status.ToString(),
                rowsIn = step.RowsIn,
                rowsOut = step.RowsOut,
                filesIn = step.FilesIn,
                filesOut = step.FilesOut,
                warnings = step.Warnings,
                error = step.Error,
            }).ToArray(),
            deliveries,
            log,
            link = DataPipelineToolSupport.RunLink(services, run.RunId),
        });
    }
}

/// <summary>
/// Cancels a queued or running run, as the run page's Cancel does.
/// </summary>
public sealed class CancelDataPipelineRunTool : DataPipelineToolBase
{
    public const string TheName = "cancelDataPipelineRun";

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Cancels a data pipeline run: a queued run is cancelled at once, a running one stops at its next batch. What its destinations already delivered stays delivered.";

    /// <inheritdoc/>
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "runId": { "type": "string", "description": "The run's id." }
          },
          "required": ["runId"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc/>
    protected override Permission Permission => OrchardCorePermissions.RunDataPipelines;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, DataPipelineManager manager, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var runManager = services.GetRequiredService<DataPipelineRunManager>();
        var run = await runManager.GetAsync(Read(arguments, "runId"));

        if (run is null)
        {
            return $"Nothing was cancelled: no data pipeline run has the id '{Read(arguments, "runId")}'.";
        }

        if (run.IsCompleted)
        {
            return $"Nothing was cancelled: the run already ended ({run.Status}).";
        }

        await runManager.CancelAsync(run, user);

        return run.Status == DataPipelineRunStatus.Queued || run.IsCompleted
            ? $"The run of '{run.PipelineName}' was cancelled."
            : $"The run of '{run.PipelineName}' stops at its next batch.";
    }
}
