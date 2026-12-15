using System.Linq.Expressions;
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
/// One row per agreement amendment: what changed, why and when.
/// </summary>
public sealed class AgreementAmendmentsDataSet : IndexedReportDataSet<AgreementAmendment, AgreementAmendmentIndex>, IAgreementsReportDataSet
{
    /// <summary>
    /// The data set's name.
    /// </summary>
    public const string DataSetName = "AgreementAmendments";

    private readonly ISession _session;
    private readonly IAgreementAccessService _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementAmendmentsDataSet"/> class.
    /// </summary>
    public AgreementAmendmentsDataSet(ISession session, IAuthorizationService authorizationService, IAgreementAccessService access, IStringLocalizer<AgreementAmendmentsDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Agreement amendments"], stringLocalizer["One row per amendment of an agreement: its number, effective day, reason and changes."]),
            session,
            authorizationService,
            AgreementsConstants.CollectionName,
            AgreementsPermissions.ViewAccountAgreements)
    {
        _session = session;
        _access = access;

        var S = stringLocalizer;
        var group = S["Amendment"].Value;

        AddField("AmendmentId", S["Amendment ID"], DataFieldType.Text, record => record.ItemId, group).Identifier();
        AddField(AgreementRegisterDataSet.AgreementIdField, S["Agreement ID"], DataFieldType.Text, record => record.AgreementId, group)
            .Identifier(new DataFieldReference(AgreementsReportDataSource.Name, AgreementRegisterDataSet.DataSetName, AgreementRegisterDataSet.AgreementIdField));
        AddField(nameof(AgreementAmendment.AgreementNumber), S["Agreement number"], DataFieldType.Text, record => record.AgreementNumber, group);
        AddField(nameof(AgreementAmendment.Sequence), S["Amendment number"], DataFieldType.Integer, record => record.Sequence, group);
        AddField(nameof(AgreementAmendment.EffectiveDate), S["Effective"], DataFieldType.Date, record => record.EffectiveDate.ToDateTime(TimeOnly.MinValue), group);
        AddField(nameof(AgreementAmendment.Reason), S["Reason"], DataFieldType.Text, record => record.Reason, group);
        AddField(nameof(AgreementAmendment.Changes), S["Changes"], DataFieldType.Text, record => string.Join("; ", record.Changes ?? []), group);
        AddField(nameof(AgreementAmendment.UserName), S["By"], DataFieldType.Text, record => record.UserName, group);
        AddField(nameof(AgreementAmendment.CreatedUtc), S["Made"], DataFieldType.DateTime, record => record.CreatedUtc, group);

        CompleteDescription();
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
