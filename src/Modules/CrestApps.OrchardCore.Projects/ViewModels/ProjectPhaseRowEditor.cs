namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// One row of the phases editor, as its partial draws it for a saved row and for the add button's template.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record ProjectPhaseRowEditor(string Prefix, string Key, ProjectPhaseRow Row, ProjectPhasesViewModel Editor);
