using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.ViewModels;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Seo.Drivers;

/// <summary>
/// The Search Optimization part on a content item, in the editor's SEO tab.
/// </summary>
internal sealed class SearchOptimizationPartDisplayDriver : ContentPartDisplayDriver<SearchOptimizationPart>
{
    private const int MaxLines = 20;
    private const int MaxLineLength = 300;

    /// <inheritdoc/>
    public override IDisplayResult Edit(SearchOptimizationPart part, BuildPartEditorContext context)
    {
        return Initialize<SearchOptimizationPartViewModel>(GetEditorShapeType(context), model =>
        {
            model.FocusKeyphrase = part.FocusKeyphrase;
            model.RelatedKeyphrases = string.Join(Environment.NewLine, part.RelatedKeyphrases ?? []);
            model.TargetQuestions = string.Join(Environment.NewLine, part.TargetQuestions ?? []);
            model.Cornerstone = part.Cornerstone;
            model.ExcludeFromAI = part.ExcludeFromAI;
            model.ExcludeFromAudits = part.ExcludeFromAudits;
        }).Location(l => l.Zone("Parts", "10").Tab(CommonLocalizationSources.Seo, "50"));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(SearchOptimizationPart part, UpdatePartEditorContext context)
    {
        var model = new SearchOptimizationPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        part.FocusKeyphrase = Limit(model.FocusKeyphrase?.Trim());
        part.RelatedKeyphrases = Lines(model.RelatedKeyphrases);
        part.TargetQuestions = Lines(model.TargetQuestions);
        part.Cornerstone = model.Cornerstone;
        part.ExcludeFromAI = model.ExcludeFromAI;
        part.ExcludeFromAudits = model.ExcludeFromAudits;

        return Edit(part, context);
    }

    /// <summary>
    /// Splits a text into its non-empty lines, without duplicates, and keeps a reasonable number of them.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The lines.</returns>
    internal static string[] Lines(string text)
        => (text ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Limit)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxLines)
            .ToArray();

    private static string Limit(string value)
        => string.IsNullOrEmpty(value) || value.Length <= MaxLineLength
            ? value
            : value[..MaxLineLength];
}
