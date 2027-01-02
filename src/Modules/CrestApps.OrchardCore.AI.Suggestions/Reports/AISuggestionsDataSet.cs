using System.Linq.Expressions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Indexes;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Suggestions.Reports;

/// <summary>
/// One row per AI suggestion the reader may see.
/// </summary>
public sealed class AISuggestionsDataSet : IndexedReportDataSet<AISuggestion, AISuggestionIndex>, IAISuggestionsReportDataSet
{
    /// <summary>The name of the data set.</summary>
    public const string DataSetName = "AISuggestions";

    private readonly AISuggestionAccess _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionsDataSet"/> class.
    /// </summary>
    public AISuggestionsDataSet(ISession session, IAuthorizationService authorizationService, AISuggestionAccess access, IStringLocalizer<AISuggestionsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["AI suggestions"], stringLocalizer["One row per AI suggestion: its kind, the record it is about, the user it was written for, the model and its confidence, its state (accepted, rejected, applied by a rule, undone or waiting) and when it was written and decided."]),
            session,
            authorizationService,
            AISuggestionsConstants.CollectionName)
    {
        _access = access;

        var S = stringLocalizer;
        var group = S["AI suggestion"].Value;

        AddField("SuggestionId", S["Suggestion ID"], DataFieldType.Text, row => row.ItemId, group).Identifier();
        AddField(nameof(AISuggestion.Kind), S["Kind"], DataFieldType.Text, row => row.Kind, group);
        AddField("SubjectKind", S["Record kind"], DataFieldType.Text, row => row.Subject.Kind, group);
        AddField("SubjectId", S["Record ID"], DataFieldType.Text, row => row.Subject.Id, group).Identifier();
        AddField(nameof(AISuggestion.UserId), S["User ID"], DataFieldType.Text, row => row.UserId, group).Identifier();
        AddField(nameof(AISuggestion.Status), S["State"], DataFieldType.Text, row => row.Status.ToString(), group);
        AddField("Accepted", S["Accepted"], DataFieldType.Boolean, row => row.Status is AISuggestionStatus.Accepted or AISuggestionStatus.AutoApplied, group);
        AddField(nameof(AISuggestion.Confidence), S["Confidence"], DataFieldType.Decimal, row => row.Confidence, group);
        AddField(nameof(AISuggestion.Model), S["Model"], DataFieldType.Text, row => row.Model, group);
        AddField(nameof(AISuggestion.TemplateId), S["Prompt template"], DataFieldType.Text, row => row.TemplateId, group);
        AddField(nameof(AISuggestion.DecidedByUserId), S["Decided by"], DataFieldType.Text, row => row.DecidedByUserId, group);
        AddField(nameof(AISuggestion.CreatedUtc), S["Written"], DataFieldType.DateTime, row => row.CreatedUtc, group);
        AddField(nameof(AISuggestion.DecidedUtc), S["Decided"], DataFieldType.DateTime, row => row.DecidedUtc, group);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<AISuggestionIndex, DateTime>> Column)? DateColumn
        => (nameof(AISuggestion.CreatedUtc), index => index.CreatedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<AISuggestionIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<AISuggestionIndex, string>>>(StringComparer.Ordinal)
        {
            ["SuggestionId"] = index => index.ItemId,
            [nameof(AISuggestion.UserId)] = index => index.UserId,
            ["SubjectId"] = index => index.SubjectId,
        };

    /// <inheritdoc/>
    protected override void DescribeColumns(ReportIndexConditions<AISuggestionIndex> columns)
    {
        columns.Text(nameof(AISuggestion.Kind), nameof(AISuggestionIndex.Kind));
        columns.Text(nameof(AISuggestion.Status), nameof(AISuggestionIndex.Status));
        columns.Text(nameof(AISuggestion.Model), nameof(AISuggestionIndex.Model));
    }

    /// <inheritdoc/>
    protected override async Task<Func<IQueryIndex<AISuggestionIndex>, IQueryIndex<AISuggestionIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
    {
        if (await _access.GetScopeAsync(context?.User) is not { } scope || scope.IsEmpty)
        {
            return null;
        }

        if (scope.All)
        {
            return rows => rows;
        }

        var userId = scope.UserId;

        return rows => rows.Where(index => index.UserId == userId);
    }
}
