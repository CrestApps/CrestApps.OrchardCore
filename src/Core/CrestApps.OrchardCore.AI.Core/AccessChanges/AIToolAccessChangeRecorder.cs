using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Core.AccessChanges;

/// <summary>
/// Records every change to who may use an AI tool, whichever path saves it: the admin, the AI API, the AI's own tools or a
/// recipe. Catalog handlers keep each record's access settings as it was read in the scope and compare them when it is
/// saved; settings editors and controllers record their own changes.
/// </summary>
public sealed class AIToolAccessChangeRecorder
{
    // Values are written with enum names, so the record reads "Anyone" rather than a number an auditor must look up.
    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// The key, in <see cref="HttpContext.Items"/>, that marks a request with changes waiting for its form to be saved.
    /// </summary>
    internal static readonly object PendingKey = new();

    private readonly Dictionary<string, IReadOnlyDictionary<string, AIToolAccessSnapshot>> _read = new(StringComparer.Ordinal);
    private readonly List<(Func<CancellationToken, Task> Record, ModelStateDictionary ModelState)> _pending = [];
    private readonly IAIToolAccessChangeSink _sink;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolAccessChangeRecorder"/> class.
    /// </summary>
    /// <param name="sink">The sink.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, which gives the person making the change.</param>
    /// <param name="logger">The logger.</param>
    public AIToolAccessChangeRecorder(
        IAIToolAccessChangeSink sink,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AIToolAccessChangeRecorder> logger)
    {
        _sink = sink;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    /// <summary>
    /// Keeps a record's access settings as they were first read in the scope.
    /// </summary>
    /// <param name="resourceType">The type of record.</param>
    /// <param name="id">The record's ID.</param>
    /// <param name="settings">Its access settings by name.</param>
    public void Read(string resourceType, string id, IReadOnlyDictionary<string, AIToolAccessSnapshot> settings)
    {
        if (!string.IsNullOrEmpty(id) && settings is not null)
        {
            _read.TryAdd(GetKey(resourceType, id), settings);
        }
    }

    /// <summary>
    /// Records each access setting of a record that a save added, changed or removed, against the settings it had when
    /// read in the scope (nothing for a new record).
    /// </summary>
    /// <param name="resourceType">The type of record.</param>
    /// <param name="id">The record's ID.</param>
    /// <param name="name">The record's name.</param>
    /// <param name="settings">Its access settings by name, as saved.</param>
    /// <param name="created">Whether the record is new.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task SavedAsync(string resourceType, string id, string name, IReadOnlyDictionary<string, AIToolAccessSnapshot> settings, bool created, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id) || settings is null)
        {
            return;
        }

        var key = GetKey(resourceType, id);
        var before = created ? null : _read.GetValueOrDefault(key);

        // A later save in the same scope compares with this one.
        _read[key] = settings;

        foreach (var change in Compare(before, settings, unknownBefore: !created && before is null))
        {
            change.ResourceType = resourceType;
            change.ResourceId = id;
            change.ResourceName = name;

            await RecordAsync(change, cancellationToken);
        }
    }

    /// <summary>
    /// Records each access setting that differs between two snapshots, for settings saved outside a catalog, such as an
    /// exposure switch or the role a key acts as.
    /// </summary>
    /// <param name="resourceType">The type of record.</param>
    /// <param name="id">The record's ID, or the settings' name.</param>
    /// <param name="name">The record's or settings' name.</param>
    /// <param name="before">The settings before the change.</param>
    /// <param name="after">The settings after the change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task ChangedAsync(string resourceType, string id, string name, IReadOnlyDictionary<string, AIToolAccessSnapshot> before, IReadOnlyDictionary<string, AIToolAccessSnapshot> after, CancellationToken cancellationToken = default)
    {
        foreach (var change in Compare(before ?? new Dictionary<string, AIToolAccessSnapshot>(), after ?? new Dictionary<string, AIToolAccessSnapshot>(), unknownBefore: false))
        {
            change.ResourceType = resourceType;
            change.ResourceId = id;
            change.ResourceName = name;

            await RecordAsync(change, cancellationToken);
        }
    }

    /// <summary>
    /// Records a removed record's access settings.
    /// </summary>
    /// <param name="resourceType">The type of record.</param>
    /// <param name="id">The record's ID.</param>
    /// <param name="name">The record's name.</param>
    /// <param name="settings">Its access settings by name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task RemovedAsync(string resourceType, string id, string name, IReadOnlyDictionary<string, AIToolAccessSnapshot> settings, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id) || settings is null || settings.Count == 0)
        {
            return;
        }

        _read.Remove(GetKey(resourceType, id));

        foreach (var (setting, value) in settings)
        {
            await RecordAsync(new AIToolAccessChangeRecord
            {
                ResourceType = resourceType,
                ResourceId = id,
                ResourceName = name,
                Setting = setting,
                Change = AIToolAccessChangeTypes.Removed,
                Before = value.Value,
            }, cancellationToken);
        }
    }

    /// <summary>
    /// Records a change, with the person making it when the change does not name one.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <summary>
    /// Keeps changes until the request's form is known to be saved: a form whose editors each save a part, such as a
    /// group of site settings, is saved only when no editor reports an error, and an editor that runs later may. The
    /// changes are written by <see cref="FlushAsync"/>, which <see cref="AIToolAccessChangeFlushFilter"/> calls once the
    /// action has run.
    /// </summary>
    /// <param name="record">Writes the changes.</param>
    /// <param name="modelState">The form's state; the changes are written only if it is still valid.</param>
    public void Defer(Func<CancellationToken, Task> record, ModelStateDictionary modelState)
    {
        ArgumentNullException.ThrowIfNull(record);

        _pending.Add((record, modelState));

        if (_httpContextAccessor.HttpContext is { } httpContext)
        {
            httpContext.Items[PendingKey] = true;
        }
    }

    /// <summary>
    /// Writes the changes kept by <see cref="Defer"/> whose form is still valid, and drops the rest.
    /// </summary>
    /// <param name="saved">Whether the action finished without an error; when it did not, nothing is written.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task FlushAsync(bool saved, CancellationToken cancellationToken = default)
    {
        var pending = _pending.ToList();
        _pending.Clear();

        if (!saved)
        {
            return;
        }

        foreach (var (record, modelState) in pending)
        {
            if (modelState?.IsValid != false)
            {
                await record(cancellationToken);
            }
        }
    }

    public async Task RecordAsync(AIToolAccessChangeRecord change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        var user = _httpContextAccessor.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated == true)
        {
            change.ChangedById ??= user.FindFirstValue(ClaimTypes.NameIdentifier);
            change.ChangedBy ??= user.Identity.Name;
        }

        change.TraceId ??= Activity.Current?.TraceId.ToString();

        try
        {
            await _sink.RecordAsync(change, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The save goes on: a change that cannot be recorded is still logged as an error.
            _logger.LogError(ex, "A change to AI tool access could not be recorded: {ResourceType} '{ResourceId}', {Setting}.", change.ResourceType, change.ResourceId, change.Setting);
        }
    }

    /// <summary>
    /// Writes a setting as JSON for a snapshot.
    /// </summary>
    /// <param name="value">The setting.</param>
    /// <returns>The JSON; <see langword="null"/> for no setting.</returns>
    public static string ToJson(object value)
        => value is null ? null : JsonSerializer.Serialize(value, value.GetType(), _jsonOptions);

    /// <summary>
    /// Gets whether a list setting, such as roles or accepted tools, gained an entry.
    /// </summary>
    /// <param name="before">The setting before, as a JSON array or object.</param>
    /// <param name="after">The setting after.</param>
    /// <returns>Whether it gained an entry or an object entry changed.</returns>
    public static bool GainsEntries(string before, string after)
    {
        var old = ReadEntries(before);

        return ReadEntries(after).Any(entry => !old.Contains(entry));
    }

    internal static IEnumerable<AIToolAccessChangeRecord> Compare(
        IReadOnlyDictionary<string, AIToolAccessSnapshot> before,
        IReadOnlyDictionary<string, AIToolAccessSnapshot> after,
        bool unknownBefore)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        names.UnionWith(after.Keys);

        if (before is not null)
        {
            names.UnionWith(before.Keys);
        }

        foreach (var name in names)
        {
            var hadBefore = before is not null && before.TryGetValue(name, out _);
            var old = hadBefore ? before[name] : default;
            var hasAfter = after.TryGetValue(name, out var current);

            if (hadBefore && hasAfter && string.Equals(old.Value, current.Value, StringComparison.Ordinal))
            {
                continue;
            }

            if (!hadBefore && !hasAfter)
            {
                continue;
            }

            yield return new AIToolAccessChangeRecord
            {
                Setting = name,
                Change = unknownBefore ? AIToolAccessChangeTypes.Changed : !hadBefore ? AIToolAccessChangeTypes.Added : !hasAfter ? AIToolAccessChangeTypes.Removed : AIToolAccessChangeTypes.Changed,
                Before = hadBefore ? old.Value : null,
                After = hasAfter ? current.Value : null,
                Loosened = IsLoosened(hadBefore ? old : null, hasAfter ? current : null),
            };
        }
    }

    // A change with nothing known before compares with the setting's baseline: what applies when it is not set.
    private static bool IsLoosened(AIToolAccessSnapshot? before, AIToolAccessSnapshot? after)
    {
        var storedLevel = before?.Level ?? after?.Baseline;
        var postedLevel = after?.Level ?? before?.Baseline;

        if (storedLevel is { } stored && postedLevel is { } posted)
        {
            return AIToolAccessRuleEditor.GetLoosening(stored, posted) != AIToolAccessLoosening.None;
        }

        var loosens = after?.Loosens ?? before?.Loosens;

        // A setting removed is passed as null: removing some settings, such as an expiry or a list of allowed hosts,
        // lets more in.
        return loosens is not null && loosens(before?.Value, after?.Value);
    }

    private static HashSet<string> ReadEntries(string json)
    {
        var entries = new HashSet<string>(StringComparer.Ordinal);

        if (string.IsNullOrEmpty(json))
        {
            return entries;
        }

        using var document = JsonDocument.Parse(json);

        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in document.RootElement.EnumerateArray())
            {
                entries.Add(item.ToString());
            }
        }
        else if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in document.RootElement.EnumerateObject())
            {
                entries.Add(property.Name + "=" + property.Value.ToString());
            }
        }
        else
        {
            entries.Add(document.RootElement.ToString());
        }

        return entries;
    }

    private static string GetKey(string resourceType, string id)
        => resourceType + "/" + id;
}
