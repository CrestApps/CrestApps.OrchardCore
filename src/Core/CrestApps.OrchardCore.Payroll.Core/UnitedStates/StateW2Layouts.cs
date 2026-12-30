using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// The states' W-2 files.
/// </summary>
public static class StateW2Layouts
{
    private const string ResourceName = "CrestApps.OrchardCore.Payroll.Core.state-w2-files.json";

    private static readonly JsonSerializerOptions _options = new() { Converters = { new JsonStringEnumConverter() } };

    /// <summary>Gets the states with a rule about Forms W-2. A state without an income tax has none.</summary>
    public static IReadOnlyDictionary<string, StateW2Layout> All { get; } = Load();

    /// <summary>
    /// Gets a state's file.
    /// </summary>
    /// <param name="jurisdiction">The state, such as US-OH.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="InvalidOperationException">When the state has no file, or this site can't write it.</exception>
    public static StateW2Layout Get(string jurisdiction)
    {
        if (string.IsNullOrEmpty(jurisdiction) || !All.TryGetValue(jurisdiction, out var layout))
        {
            throw new InvalidOperationException($"This site has no W-2 file for {(string.IsNullOrEmpty(jurisdiction) ? "a state that isn't given" : jurisdiction)}.");
        }

        return layout.Status switch
        {
            StateW2FileStatus.NotFiled => throw new InvalidOperationException($"There is no file to make: {layout.Reason}"),
            StateW2FileStatus.Refused => throw new InvalidOperationException($"The W-2 file of {layout.Name} can't be made here: {layout.Reason}"),
            _ => layout,
        };
    }

    private static Dictionary<string, StateW2Layout> Load()
    {
        using var stream = typeof(StateW2Layouts).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The resource {ResourceName} is missing.");

        return JsonSerializer.Deserialize<List<StateW2Layout>>(stream, _options).ToDictionary(layout => layout.Jurisdiction, StringComparer.OrdinalIgnoreCase);
    }
}
