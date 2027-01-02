using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// What the pages of an estimate offer from the features that are on: the work roles, stages and conversion targets of its
/// lines, and what each section was or can be turned into.
/// </summary>
internal sealed class EstimateEditorChoices
{
    private readonly IEnumerable<IEstimateConversionTarget> _targets;
    private readonly EstimateConversionTargetNames _names;
    private readonly IRecordDirectory _records;
    private readonly IWorkRoleManager _workRoles;
    private readonly ITimeStageManager _stages;

    public EstimateEditorChoices(
        IEnumerable<IEstimateConversionTarget> targets,
        EstimateConversionTargetNames names,
        IRecordDirectory records = null,
        IWorkRoleManager workRoles = null,
        ITimeStageManager stages = null)
    {
        _targets = targets;
        _names = names;
        _records = records;
        _workRoles = workRoles;
        _stages = stages;
    }

    /// <summary>
    /// Gets the sections in the accepted offer, with what they were turned into (and its link, when its kind is a record
    /// others can link to) or what can be made of them.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="invoicedPercents">How much of each section was invoiced.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The sections.</returns>
    public async Task<List<EstimateSectionConversionViewModel>> GetSectionsAsync(Estimate estimate, IReadOnlyDictionary<string, decimal> invoicedPercents, CancellationToken cancellationToken)
    {
        var targets = _targets.ToList();
        var onNeither = EstimateOrders.GetNeitherOrderedNorInvoiced(estimate, invoicedPercents).Select(section => section.Id).ToHashSet(StringComparer.Ordinal);
        var made = estimate.Conversions
            .Where(conversion => conversion.Status == EstimateConversionStatus.Done)
            .Select(conversion => RecordRef.TryParse(conversion.TargetRef, out var record) ? record : default)
            .Where(record => !record.IsEmpty)
            .ToList();
        var records = made.Count > 0 && _records is not null
            ? await _records.GetSummariesAsync(made, cancellationToken)
            : new Dictionary<RecordRef, RecordSummary>();

        return [.. EstimateSections.Of(estimate)
            .Where(section => section.IncludedLines.Any(line => line.HasAmount) &&
                (onNeither.Contains(section.Id) ||
                    estimate.Conversions.Any(conversion => string.Equals(conversion.SectionId, section.Id, StringComparison.Ordinal)) ||
                    targets.Any(target => target.CanBeChosen && target.CanConvert(estimate, section))))
            .Select(section =>
            {
                var conversion = estimate.Conversions.FirstOrDefault(candidate => string.Equals(candidate.SectionId, section.Id, StringComparison.Ordinal));

                return new EstimateSectionConversionViewModel
                {
                    Section = section,
                    Conversion = conversion,
                    Record = conversion is { Status: EstimateConversionStatus.Done } && RecordRef.TryParse(conversion.TargetRef, out var record) && records.TryGetValue(record, out var summary) ? summary : null,
                    Targets = [.. targets.Where(target => target.CanBeChosen && target.CanConvert(estimate, section)).Select(target => target.Name)],
                    IsOrdered = conversion is { Status: EstimateConversionStatus.Done } && EstimateOrders.IsOrder(conversion.Target),
                    IsOnNeither = onNeither.Contains(section.Id),
                };
            })];
    }

    /// <summary>
    /// Gets the work roles, stages and conversion targets the lines editor offers.
    /// </summary>
    /// <param name="estimate">The estimate, whose lines keep the roles and stages they use.</param>
    /// <param name="canSeeCost">Whether the user may see cost rates.</param>
    /// <returns>The choices.</returns>
    public async Task<EstimateLinesEditorOptions> GetLineOptionsAsync(Estimate estimate, bool canSeeCost)
    {
        var options = new EstimateLinesEditorOptions
        {
            CanSeeCost = canSeeCost,
            ConversionTargets = [.. _targets
                .Where(target => target.CanBeChosen)
                .Select(target => new SelectListItem(_names.NameOf(target.Name), target.Name))
                .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase)],
        };

        if (_workRoles is not null)
        {
            var used = estimate.Lines.Select(line => line.EstimateOptions?.WorkRoleId).Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);

            options.WorkRoles = [.. (await _workRoles.GetAllAsync())
                .Where(role => role.Active || used.Contains(role.ItemId))
                .OrderBy(role => role.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(role => new SelectListItem(role.Name, role.ItemId))];
        }

        if (_stages is not null)
        {
            var used = estimate.Lines.Select(line => line.EstimateOptions?.TimeStageId).Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);

            options.TimeStages = [.. (await _stages.GetAllAsync())
                .Where(stage => stage.Enabled || used.Contains(stage.ItemId))
                .OrderBy(stage => stage.Position)
                .Select(stage => new SelectListItem(stage.Name, stage.ItemId))];
        }

        return options;
    }
}
