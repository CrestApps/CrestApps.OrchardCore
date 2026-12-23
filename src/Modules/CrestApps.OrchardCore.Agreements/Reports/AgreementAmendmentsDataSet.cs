using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using YesSql;
using YesSql.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.Reports;

/// <summary>
/// One amendment, with the changes its reader may see.
/// </summary>
/// <param name="Amendment">The amendment.</param>
/// <param name="Changes">What changed, without money for a reader who may not see it.</param>
public sealed record AgreementAmendmentRow(AgreementAmendment Amendment, IReadOnlyList<string> Changes);

/// <summary>
/// One row per agreement amendment: what changed, why and when. Someone without
/// <see cref="AgreementsPermissions.ViewAgreementFinancials"/> reads the changes without prices, costs and recurring lines.
/// </summary>
public sealed class AgreementAmendmentsDataSet : IndexedReportDataSet<AgreementAmendment, AgreementAmendmentIndex, AgreementAmendmentRow>, IAgreementsReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "AgreementAmendments";

    private readonly ISession _session;
    private readonly IAgreementAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAgreementAmendmentService _amendments;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementAmendmentsDataSet"/> class.
    /// </summary>
    public AgreementAmendmentsDataSet(ISession session, IAuthorizationService authorizationService, IAgreementAccessService access, IAgreementAmendmentService amendments, IStringLocalizer<AgreementAmendmentsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Agreement amendments"], stringLocalizer["One row per amendment of an agreement: its number, effective day, reason and changes."]),
            session,
            authorizationService,
            AgreementsConstants.CollectionName,
            AgreementsPermissions.ViewAccountAgreements)
    {
        _session = session;
        _access = access;
        _authorizationService = authorizationService;
        _amendments = amendments;

        var S = stringLocalizer;
        var group = S["Amendment"].Value;

        AddField("AmendmentId", S["Amendment ID"], DataFieldType.Text, row => row.Amendment.ItemId, group).Identifier();
        AddField(AgreementRegisterDataSet.AgreementIdField, S["Agreement ID"], DataFieldType.Text, row => row.Amendment.AgreementId, group)
            .Identifier(new DataFieldReference(AgreementsReportDataSource.Name, AgreementRegisterDataSet.DataSetName, AgreementRegisterDataSet.AgreementIdField));
        AddField(nameof(AgreementAmendment.AgreementNumber), S["Agreement number"], DataFieldType.Text, row => row.Amendment.AgreementNumber, group);
        AddField(nameof(AgreementAmendment.Sequence), S["Amendment number"], DataFieldType.Integer, row => row.Amendment.Sequence, group);
        AddField(nameof(AgreementAmendment.EffectiveDate), S["Effective"], DataFieldType.Date, row => row.Amendment.EffectiveDate.ToDateTime(TimeOnly.MinValue), group);
        AddField(nameof(AgreementAmendment.Reason), S["Reason"], DataFieldType.Text, row => row.Amendment.Reason, group);
        AddField(nameof(AgreementAmendment.Changes), S["Changes"], DataFieldType.Text, row => string.Join("; ", row.Changes ?? []), group);
        AddField(nameof(AgreementAmendment.UserName), S["By"], DataFieldType.Text, row => row.Amendment.UserName, group);
        AddField(nameof(AgreementAmendment.CreatedUtc), S["Made"], DataFieldType.DateTime, row => row.Amendment.CreatedUtc, group);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IEnumerable<AgreementAmendmentRow> GetRows(AgreementAmendment document)
        => [new AgreementAmendmentRow(document, document.Changes)];

    /// <inheritdoc/>
    protected override async IAsyncEnumerable<AgreementAmendmentRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var seesMoney = query.Context?.User is { } user && await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.ViewAgreementFinancials);

        await foreach (var row in base.LoadAsync(query, cancellationToken))
        {
            yield return row with { Changes = await _amendments.DescribeAsync(row.Amendment, seesMoney, cancellationToken) };
        }
    }

    /// <inheritdoc/>
    protected override (string Field, Expression<Func<AgreementAmendmentIndex, DateTime>> Column)? DateColumn
        => (nameof(AgreementAmendment.CreatedUtc), index => index.CreatedUtc);

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<AgreementAmendmentIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<AgreementAmendmentIndex, string>>>(StringComparer.Ordinal)
        {
            ["AmendmentId"] = index => index.ItemId,
            [AgreementRegisterDataSet.AgreementIdField] = index => index.AgreementId,
        };

    /// <inheritdoc/>
    protected override async Task<Func<IQueryIndex<AgreementAmendmentIndex>, IQueryIndex<AgreementAmendmentIndex>>> RestrictAsync(DataSourceContext context, CancellationToken cancellationToken)
    {
        var agreementIds = await AgreementReportScope.GetAgreementIdsAsync(_access, _session, context, cancellationToken);

        if (agreementIds is null)
        {
            return rows => rows;
        }

        if (agreementIds.Count == 0)
        {
            return null;
        }

        var ids = agreementIds.ToArray();

        return rows => rows.Where(index => index.AgreementId.IsIn(ids));
    }
}
