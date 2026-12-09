using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Assessments.ViewModels;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Assessments.Services;

/// <summary>
/// The rules of a grade scale, as the Grade scales page and the <c>gradeScale</c> record kind of the AI record tools
/// apply them: the bands a form gives (rows with a percentage and a label, the highest first, between 0 and 100), a
/// name no other scale has, and bands down to 0% that each start at their own percentage.
/// </summary>
public sealed class GradeScaleEditor
{
    private readonly GradeScaleStore _store;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="GradeScaleEditor"/> class.
    /// </summary>
    /// <param name="store">The grade scale store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public GradeScaleEditor(GradeScaleStore store, IStringLocalizer<GradeScaleEditor> stringLocalizer)
    {
        _store = store;
        S = stringLocalizer;
    }

    /// <summary>
    /// Turns the rows of the form into bands: rows without a percentage or a label are left out, percentages are kept
    /// between 0 and 100, and the bands are ordered from the highest.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>The bands.</returns>
    public static List<GradeBand> ToBands(IEnumerable<GradeBandRowViewModel> rows)
        => (rows ?? [])
            .Where(band => band?.MinPercent is not null && !string.IsNullOrWhiteSpace(band.Label))
            .Select(band => new GradeBand { MinPercent = Math.Clamp(band.MinPercent.Value, 0, 100), Label = band.Label.Trim(), Passing = band.Passing })
            .OrderByDescending(band => band.MinPercent)
            .ToList();

    /// <summary>
    /// Checks a scale before it is saved.
    /// </summary>
    /// <param name="scale">The scale with the name and bands to save.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The problems, each with the name of its field (empty for the whole scale); none when it can be saved.</returns>
    public async Task<IReadOnlyList<(string Field, LocalizedString Message)>> ValidateAsync(GradeScale scale, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scale);

        var problems = new List<(string, LocalizedString)>();
        var bands = scale.Bands ?? [];

        if (string.IsNullOrWhiteSpace(scale.Name))
        {
            problems.Add((nameof(GradeScale.Name), S["Give the scale a name."]));
        }
        else if (await _store.FindByNameAsync(scale.Name.Trim(), cancellationToken) is { } other && other.ItemId != scale.ItemId)
        {
            problems.Add((nameof(GradeScale.Name), S["Another scale has this name."]));
        }

        if (bands.Count == 0 || bands.Min(band => band.MinPercent) != 0)
        {
            problems.Add((string.Empty, S["Add bands down to 0%, so every percentage has a grade."]));
        }
        else if (bands.Select(band => band.MinPercent).Distinct().Count() != bands.Count)
        {
            problems.Add((string.Empty, S["Two bands start at the same percentage."]));
        }

        return problems;
    }

    /// <summary>
    /// Saves a checked scale: a new one is created, another updated.
    /// </summary>
    /// <param name="scale">The scale.</param>
    /// <param name="isNew">Whether the scale is new.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>A task that completes when the scale is saved.</returns>
    public async Task SaveAsync(GradeScale scale, bool isNew, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scale);

        scale.Name = scale.Name?.Trim();
        scale.Bands = [.. (scale.Bands ?? []).OrderByDescending(band => band.MinPercent)];

        if (isNew || string.IsNullOrEmpty(scale.ItemId))
        {
            await _store.CreateAsync(scale, cancellationToken);
        }
        else
        {
            await _store.UpdateAsync(scale, cancellationToken);
        }
    }
}
