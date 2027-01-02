namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// One declaration of a stylesheet.
/// </summary>
/// <param name="Rule">A number the declarations of one rule share.</param>
/// <param name="Selector">The selector.</param>
/// <param name="Property">The property, in lower case unless it is a variable.</param>
/// <param name="Value">The value.</param>
internal readonly record struct StylesheetDeclaration(int Rule, string Selector, string Property, string Value);
