using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.AI.Agent.Editors;

/// <summary>
/// Replays the admin editor of any model that has a display manager (an index profile, for example) the way its admin
/// page does: build the editor through the model's display drivers, read the view models they filled, and post changed
/// values back through the same drivers. The editor replay itself is <see cref="EditorReplay"/>.
/// </summary>
internal static class DisplayEditorReplay
{
    /// <summary>
    /// Builds the editor of a model as its admin page does.
    /// </summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="model">The model; the drivers only read it.</param>
    /// <param name="isNew">Whether the model is new.</param>
    /// <returns>The editor, or <see langword="null"/> when no driver adds an editor.</returns>
    public static async Task<EditorModel> BuildAsync<TModel>(IServiceProvider services, TModel model, bool isNew)
        where TModel : class
    {
        var shape = await services.GetRequiredService<IDisplayManager<TModel>>()
            .BuildEditorAsync(model, new FormValuesModelUpdater(services, GetHttpContext(services), null), isNew, string.Empty, string.Empty);

        return EditorReplay.Capture(services, shape, new EditorModel());
    }

    /// <summary>
    /// Checks the changes against the editor, then posts every field of the editor with the changes merged over the
    /// current values through the model's display drivers, as a form post of the admin page does.
    /// </summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="model">The model the drivers change.</param>
    /// <param name="isNew">Whether the model is new.</param>
    /// <param name="editor">The editor built from the current model.</param>
    /// <param name="changes">The changes, keyed by section and then by field.</param>
    /// <param name="readTool">The tool that shows the fields, named in the errors.</param>
    /// <returns>The problems with the changes, or the model state of the post when there were none.</returns>
    public static async Task<(List<string> Problems, ModelStateDictionary ModelState)> ReplayAsync<TModel>(
        IServiceProvider services,
        TModel model,
        bool isNew,
        EditorModel editor,
        JsonObject changes,
        string readTool)
        where TModel : class
    {
        if (editor.Unsupported.Count > 0)
        {
            return ([$"this editor cannot be changed from the chat because {string.Join("; ", editor.Unsupported)}. A person can change it on the admin page."], null);
        }

        var problems = EditorReplay.ValidateChanges(editor, changes, out var normalized, readTool);

        if (problems.Count > 0)
        {
            return (problems, null);
        }

        var updater = new FormValuesModelUpdater(services, GetHttpContext(services), EditorReplay.BuildFormValues(editor, normalized));

        await services.GetRequiredService<IDisplayManager<TModel>>().UpdateEditorAsync(model, updater, isNew, string.Empty, string.Empty);

        return ([], updater.ModelState);
    }

    /// <summary>
    /// Describes the sections of an editor for the model, with their values and, when asked, their schema.
    /// </summary>
    /// <param name="editor">The editor.</param>
    /// <param name="withSchema">Whether to add each section's field schema.</param>
    /// <returns>The sections.</returns>
    public static List<object> Describe(EditorModel editor, bool withSchema)
        => editor.Sections
            .Select(section => withSchema
                ? (object)new { name = section.Name, values = EditorReplay.DescribeValues(section), schema = EditorReplay.BuildSchema(section) }
                : new { name = section.Name, values = EditorReplay.DescribeValues(section) })
            .ToList();

    /// <summary>
    /// Lists the errors of a post, by field.
    /// </summary>
    /// <param name="modelState">The model state of the post.</param>
    /// <returns>The errors.</returns>
    public static List<object> DescribeErrors(ModelStateDictionary modelState)
        => modelState
            .Where(entry => entry.Value.Errors.Count > 0)
            .SelectMany(entry => entry.Value.Errors.Select(error => (object)new
            {
                field = string.IsNullOrEmpty(entry.Key) ? null : entry.Key,
                message = string.IsNullOrEmpty(error.ErrorMessage) ? "The value is not valid." : error.ErrorMessage,
            }))
            .ToList();

    private static HttpContext GetHttpContext(IServiceProvider services)
        => services.GetService<IHttpContextAccessor>()?.HttpContext;
}
