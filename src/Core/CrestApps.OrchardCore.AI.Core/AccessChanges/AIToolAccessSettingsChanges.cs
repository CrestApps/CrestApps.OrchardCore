using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Recipes.Events;

namespace CrestApps.OrchardCore.AI.Core.AccessChanges;

/// <summary>
/// Records the access changes a settings editor makes, such as an exposure switch, the tools picked for a server or the
/// role a key acts as. A change is recorded once the action has run, if the form is still valid: the settings are saved
/// only when none of the form's editors reports an error.
/// </summary>
public static class AIToolAccessSettingsChanges
{
    /// <summary>
    /// The type of record, as recorded, for site settings.
    /// </summary>
    public const string SettingsResourceType = "Settings";

    /// <summary>
    /// Gets the snapshot of a switch that lets in more when turned on.
    /// </summary>
    /// <param name="on">Whether it is on.</param>
    /// <returns>The snapshot.</returns>
    public static AIToolAccessSnapshot? ForSwitch(bool on)
        => AIToolAccessSnapshots.ForValue(on ? "true" : "false", (_, after) => after == AIToolAccessChangeRecorder.ToJson("true"));

    /// <summary>
    /// Gets the snapshot of a list that lets in more when it gains an entry, sorted so order is no change.
    /// </summary>
    /// <param name="values">The list.</param>
    /// <returns>The snapshot, or <see langword="null"/> when it is empty.</returns>
    public static AIToolAccessSnapshot? ForList(IEnumerable<string> values)
        => AIToolAccessSnapshots.ForEntries(values?.Where(value => !string.IsNullOrEmpty(value)).Order(StringComparer.Ordinal).ToList());

    /// <summary>
    /// Records the changes between two snapshots of a record's or settings' access settings, once the action has run and
    /// if the form is still valid (see <see cref="AIToolAccessChangeRecorder.Defer"/>).
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor, which gives the recorder and the person.</param>
    /// <param name="resourceType">The type of record.</param>
    /// <param name="id">The record's ID, or the settings' name.</param>
    /// <param name="name">The record's or settings' name.</param>
    /// <param name="before">The settings before the change.</param>
    /// <param name="after">The settings after the change.</param>
    /// <param name="modelState">The form's model state; nothing is recorded when it is not valid.</param>
    /// <returns>A task.</returns>
    public static Task RecordAsync(
        IHttpContextAccessor httpContextAccessor,
        string resourceType,
        string id,
        string name,
        IReadOnlyDictionary<string, AIToolAccessSnapshot> before,
        IReadOnlyDictionary<string, AIToolAccessSnapshot> after,
        ModelStateDictionary modelState)
    {
        if (modelState?.IsValid == false)
        {
            return Task.CompletedTask;
        }

        var recorder = GetRecorder(httpContextAccessor?.HttpContext);

        // Another editor of the same form may still report an error, and then nothing is saved: the changes are written
        // once the action has run, only if the form is still valid.
        recorder?.Defer(cancellationToken => recorder.ChangedAsync(resourceType, id, name, before, after, cancellationToken), modelState);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Writes the changes kept by <see cref="RecordAsync"/> once the settings are saved, or drops them when they are not.
    /// A controller's action needs no call: <see cref="AIToolAccessChangeFlushFilter"/> does this after it. Code that
    /// saves an editor outside an action, such as an AI tool in a chat, calls it after its own save.
    /// </summary>
    /// <param name="httpContext">The HTTP context.</param>
    /// <param name="saved">Whether the settings were saved.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public static Task FlushAsync(HttpContext httpContext, bool saved, CancellationToken cancellationToken = default)
        => GetRecorder(httpContext)?.FlushAsync(saved, cancellationToken) ?? Task.CompletedTask;

    // The scope the code runs in, whose database session is committed when it ends. In a chat over a WebSocket that is
    // the scope of the message, while the request's own lives as long as the connection.
    private static AIToolAccessChangeRecorder GetRecorder(HttpContext httpContext)
        => (ShellScope.Services ?? httpContext?.RequestServices)?.GetService<AIToolAccessChangeRecorder>();

    /// <summary>
    /// Records the access changes a recipe's Settings step makes to a group of site settings, as the settings editor
    /// records them. Register it once for each settings type whose editor records changes.
    /// </summary>
    /// <typeparam name="TSettings">The settings.</typeparam>
    /// <param name="services">The services.</param>
    /// <param name="id">The settings' name, as recorded; the same as the editor's.</param>
    /// <param name="name">The settings' display name, as recorded.</param>
    /// <param name="getAccessSettings">Gets what in the settings decides access; the same as the editor's.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddAIToolAccessSettingsRecipeEvents<TSettings>(
        this IServiceCollection services,
        string id,
        string name,
        Func<TSettings, IReadOnlyDictionary<string, AIToolAccessSnapshot>> getAccessSettings)
        where TSettings : new()
    {
        ArgumentNullException.ThrowIfNull(services);

        // One instance, so the settings read before a step are found after it.
        var events = new AIToolAccessSettingsRecipeEvents<TSettings>(id, name, getAccessSettings);

        return services.AddTransient<IRecipeEventHandler>(_ => events);
    }

    /// <summary>
    /// Builds a record's or settings' access settings from named snapshots, leaving out the ones not set.
    /// </summary>
    /// <param name="snapshots">The snapshots by name.</param>
    /// <returns>The settings.</returns>
    public static IReadOnlyDictionary<string, AIToolAccessSnapshot> Build(params (string Name, AIToolAccessSnapshot? Snapshot)[] snapshots)
    {
        var settings = new Dictionary<string, AIToolAccessSnapshot>(StringComparer.Ordinal);

        foreach (var (name, snapshot) in snapshots)
        {
            AIToolAccessSnapshots.Add(settings, name, snapshot);
        }

        return settings;
    }
}
