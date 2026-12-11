using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.AI.Agent.Editors;

internal sealed class AIFilterEditor(IServiceProvider services) : IAIFilterEditor
{
    public async Task<(object Sections, object Errors)> BindAsync<T>(T filter, JsonObject changes, params string[] reserved) where T : class
    {
        var editor = await DisplayEditorReplay.BuildAsync(services, filter, false);

        foreach (var section in editor.Sections)
        {
            section.Fields.RemoveAll(field => reserved.Contains(field.Name, StringComparer.OrdinalIgnoreCase));

            foreach (var name in section.Values.Select(pair => pair.Key).ToArray())
            {
                if (reserved.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    section.Values.Remove(name);
                }
            }
        }

        editor.Sections.RemoveAll(section => section.Fields.Count == 0);
        var sections = DisplayEditorReplay.Describe(editor, true);

        if (changes is null)
        {
            return (sections, editor.Unsupported.Count > 0 ? editor.Unsupported : null);
        }

        var (problems, state) = await DisplayEditorReplay.ReplayAsync(services, filter, false, editor, changes, "getReport");

        if (problems.Count > 0)
        {
            return (sections, problems);
        }

        return (sections, state.IsValid ? null : DisplayEditorReplay.DescribeErrors(state));
    }
}
