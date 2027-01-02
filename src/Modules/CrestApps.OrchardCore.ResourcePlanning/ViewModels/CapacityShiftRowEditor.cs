namespace CrestApps.OrchardCore.ResourcePlanning.ViewModels;

/// <summary>
/// One row of a capacity profile's shift pattern, as its partial draws it for a saved row and for the add button's template.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record CapacityShiftRowEditor(string Prefix, string Key, CapacityShiftRowViewModel Row, CapacityProfileWorkingTimeViewModel Editor);
