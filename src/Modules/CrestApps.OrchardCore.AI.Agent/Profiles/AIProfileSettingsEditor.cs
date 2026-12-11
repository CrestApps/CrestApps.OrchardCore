using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Agent.Editors;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.AI.Agent.Profiles;

/// <summary>
/// Replays the editor of an AI profile or profile template the way its admin page does: it builds the editor through
/// the display drivers of every AI feature (analytics, data extraction, post-session tasks, guardrails, data privacy,
/// prompt security, session, voice, speech, response handler, admin menu, memory, documents, WebMCP, orchestrators,
/// flow...), reads the view models they filled, and posts changed values back through the same drivers, so their
/// validation stays theirs. The editor replay itself is <see cref="EditorReplay"/>.
/// </summary>
internal static class AIProfileSettingsEditor
{
    /// <summary>
    /// The tool that shows the sections and fields, named in the errors.
    /// </summary>
    public const string ReadTool = "getAIProfileSettings";

    /// <summary>
    /// Builds the editor of a profile as its edit page does.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="profile">The profile; a copy is used, so the profile is not changed.</param>
    /// <returns>The editor, or <see langword="null"/> when no driver adds an editor.</returns>
    public static async Task<EditorModel> BuildAsync(IServiceProvider services, AIProfile profile)
    {
        var shape = await services.GetRequiredService<IDisplayManager<AIProfile>>()
            .BuildEditorAsync(profile.Clone(), CreateUpdater(services, null), false, string.Empty, string.Empty);

        return EditorReplay.Capture(services, shape, new EditorModel());
    }

    /// <summary>
    /// Builds the editor of a profile template as its edit page does.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="template">The template; a copy is used, so the template is not changed.</param>
    /// <returns>The editor, or <see langword="null"/> when no driver adds an editor.</returns>
    public static async Task<EditorModel> BuildAsync(IServiceProvider services, AIProfileTemplate template)
    {
        var shape = await services.GetRequiredService<IDisplayManager<AIProfileTemplate>>()
            .BuildEditorAsync(template.Clone(), CreateUpdater(services, null), false, string.Empty, string.Empty);

        return EditorReplay.Capture(services, shape, new EditorModel());
    }

    /// <summary>
    /// Posts form values to the editor of a profile through its display drivers, as the edit page's form post does.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="profile">The profile the drivers change.</param>
    /// <param name="formValues">The form values, from <see cref="EditorReplay.BuildFormValues"/>.</param>
    /// <returns>The updater with the model state of the post.</returns>
    public static async Task<IUpdateModel> ReplayAsync(IServiceProvider services, AIProfile profile, Dictionary<string, StringValues> formValues)
    {
        var updater = CreateUpdater(services, formValues);

        await services.GetRequiredService<IDisplayManager<AIProfile>>()
            .UpdateEditorAsync(profile, updater, false, string.Empty, string.Empty);

        return updater;
    }

    /// <summary>
    /// Posts form values to the editor of a profile template through its display drivers.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="template">The template the drivers change.</param>
    /// <param name="formValues">The form values, from <see cref="EditorReplay.BuildFormValues"/>.</param>
    /// <returns>The updater with the model state of the post.</returns>
    public static async Task<IUpdateModel> ReplayAsync(IServiceProvider services, AIProfileTemplate template, Dictionary<string, StringValues> formValues)
    {
        var updater = CreateUpdater(services, formValues);

        await services.GetRequiredService<IDisplayManager<AIProfileTemplate>>()
            .UpdateEditorAsync(template, updater, false, string.Empty, string.Empty);

        return updater;
    }

    /// <summary>
    /// Lists the errors of a post, by field.
    /// </summary>
    /// <param name="updater">The updater of the post.</param>
    /// <returns>The errors.</returns>
    public static List<object> DescribeErrors(IUpdateModel updater)
        => updater.ModelState
            .Where(entry => entry.Value.Errors.Count > 0)
            .SelectMany(entry => entry.Value.Errors.Select(error => (object)new
            {
                field = string.IsNullOrEmpty(entry.Key) ? null : entry.Key,
                message = string.IsNullOrEmpty(error.ErrorMessage) ? "The value is not valid." : error.ErrorMessage,
            }))
            .ToList();

    private static FormValuesModelUpdater CreateUpdater(IServiceProvider services, Dictionary<string, StringValues> formValues)
        => new(services, services.GetService<IHttpContextAccessor>()?.HttpContext, formValues);
}
