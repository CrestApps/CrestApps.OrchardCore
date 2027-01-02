using System.Linq.Expressions;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Reports.Designer.DataSources;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Reports.DataSources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// One row per ticket template of the Tickets data source: its ticket type, routing, estimate, and how many checklist
/// items and child tickets it has. Read by people who manage ticket templates.
/// </summary>
internal sealed class TicketTemplatesReportDataSet : IndexedReportDataSet<TicketTemplate, TicketTemplateIndex>, ITicketReportDataSet
{
    /// <summary>
    /// The data set's technical name.
    /// </summary>
    public const string DataSetName = "TicketTemplates";

    public TicketTemplatesReportDataSet(ISession session, IAuthorizationService authorizationService, IStringLocalizer<TicketTemplatesReportDataSet> stringLocalizer)
        : base(
            new DataSetDescriptor(DataSetName, stringLocalizer["Ticket templates"], stringLocalizer["One row per ticket template: its ticket type, routing, estimate, checklist and child tickets."]),
            session,
            authorizationService,
            TicketsConstants.CollectionName,
            TicketsPermissions.ManageTicketTemplates)
    {
        var S = stringLocalizer;
        var group = S["Template"].Value;
        var routing = S["Routing"].Value;

        AddField("TemplateId", S["Template ID"], DataFieldType.Text, record => record.ItemId, group).Identifier();
        AddField("Name", S["Name"], DataFieldType.Text, record => record.Name, group);
        AddField("Description", S["Description"], DataFieldType.Text, record => record.Description, group);
        AddField("TicketType", S["Ticket type"], DataFieldType.Text, record => record.TicketType, group);
        AddField("Subject", S["Subject"], DataFieldType.Text, record => record.Subject, group);
        AddField("CategoryId", S["Category ID"], DataFieldType.Text, record => record.CategoryId, routing).Identifier(TicketReportDataSets.Category());
        AddField("DeskId", S["Desk ID"], DataFieldType.Text, record => record.DeskId, routing);
        AddField("TeamId", S["Team ID"], DataFieldType.Text, record => record.TeamId, routing);
        AddField("PriorityId", S["Priority ID"], DataFieldType.Text, record => record.PriorityId, routing);
        AddField("StatusId", S["Starting status ID"], DataFieldType.Text, record => record.StatusId, routing);
        AddField("EstimatedMinutes", S["Estimate (minutes)"], DataFieldType.Integer, record => record.EstimatedMinutes, group);
        AddField("ChecklistItems", S["Checklist items"], DataFieldType.Integer, record => record.ChecklistItems?.Count ?? 0, group);
        AddField("ChildTickets", S["Child tickets"], DataFieldType.Integer, record => record.Children?.Count ?? 0, group);
        AddField("CreatedUtc", S["Created"], DataFieldType.DateTime, record => record.CreatedUtc, group);

        CompleteDescription();
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, Expression<Func<TicketTemplateIndex, string>>> KeyColumns =>
        new Dictionary<string, Expression<Func<TicketTemplateIndex, string>>>(StringComparer.Ordinal)
        {
            ["TemplateId"] = index => index.ItemId,
        };
}
