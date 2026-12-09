using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Learning.Assessments.Core.Services;
using CrestApps.OrchardCore.Learning.Assessments.Models;
using CrestApps.OrchardCore.Learning.Assessments.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Assessments.AITools;

/// <summary>
/// The <c>gradeScale</c> record kind of the generic AI record tools: grade scales are found, listed and deleted through
/// <see cref="GradeScaleStore"/>, as the Grade scales page does, and written through their editor
/// (<c>GradeScaleRecordEditorDisplayDriver</c>) with the page's rules (<see cref="GradeScaleEditor"/>).
/// </summary>
internal static class GradeScaleRecordKind
{
    /// <summary>
    /// The name of the kind.
    /// </summary>
    public const string Name = "gradeScale";

    /// <summary>
    /// The allow-listed fields of a scale.
    /// </summary>
    /// <param name="scale">The scale.</param>
    /// <returns>The fields.</returns>
    public static object Project(GradeScale scale)
        => new
        {
            id = scale.ItemId,
            name = scale.Name,
            bands = (scale.Bands ?? []).OrderByDescending(band => band.MinPercent).Select(band => new
            {
                minPercent = band.MinPercent,
                label = band.Label,
                passing = band.Passing,
            }),
        };

    /// <summary>
    /// Finds a scale by its id.
    /// </summary>
    public static async ValueTask<GradeScale> FindAsync(IServiceProvider services, string id, CancellationToken cancellationToken)
        => string.IsNullOrWhiteSpace(id) ? null : await services.GetRequiredService<GradeScaleStore>().FindByIdAsync(id.Trim(), cancellationToken);

    /// <summary>
    /// Makes a new, unsaved scale.
    /// </summary>
    public static ValueTask<GradeScale> NewAsync(IServiceProvider services, CancellationToken cancellationToken)
        => ValueTask.FromResult(new GradeScale());

    /// <summary>
    /// Lists a page of scales by name; the text matches part of the name.
    /// </summary>
    public static async ValueTask<PageResult<GradeScale>> ListAsync(IServiceProvider services, AIRecordQuery query, CancellationToken cancellationToken)
    {
        var all = (await services.GetRequiredService<GradeScaleStore>().GetAllAsync(cancellationToken))
            .Where(scale => string.IsNullOrWhiteSpace(query.Text) || (scale.Name?.Contains(query.Text.Trim(), StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(scale => scale.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Max(1, query.PageSize);

        return new PageResult<GradeScale>
        {
            Count = all.Count,
            Entries = [.. all.Skip((page - 1) * pageSize).Take(pageSize)],
        };
    }

    /// <summary>
    /// Checks a scale with the rules of the Grade scales page.
    /// </summary>
    public static async ValueTask<ValidationResultDetails> ValidateAsync(IServiceProvider services, GradeScale scale, CancellationToken cancellationToken)
    {
        var result = new ValidationResultDetails();

        foreach (var (field, message) in await services.GetRequiredService<GradeScaleEditor>().ValidateAsync(scale, cancellationToken))
        {
            result.Fail(new ValidationResult(message.Value, string.IsNullOrEmpty(field) ? Array.Empty<string>() : new[] { field }));
        }

        return result;
    }

    /// <summary>
    /// Saves a checked scale.
    /// </summary>
    public static async ValueTask SaveAsync(IServiceProvider services, GradeScale scale, bool isNew, CancellationToken cancellationToken)
        => await services.GetRequiredService<GradeScaleEditor>().SaveAsync(scale, isNew, cancellationToken);

    /// <summary>
    /// Deletes a scale, as the page's Delete button does.
    /// </summary>
    public static ValueTask<bool> DeleteAsync(IServiceProvider services, GradeScale scale, CancellationToken cancellationToken)
        => services.GetRequiredService<GradeScaleStore>().DeleteAsync(scale, cancellationToken);
}
