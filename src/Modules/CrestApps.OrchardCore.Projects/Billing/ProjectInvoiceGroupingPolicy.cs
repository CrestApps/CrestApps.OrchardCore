using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Projects.Billing;

/// <summary>
/// Groups billable items by their project, so each project is invoiced on its own; items of no project are
/// left to the default grouping.
/// </summary>
internal sealed class ProjectInvoiceGroupingPolicy : IInvoiceGroupingPolicy
{
    public string Name => ProjectsConstants.RecordKinds.Project;

    public string GroupKeyOf(BillableItem item)
        => string.IsNullOrEmpty(item?.ProjectId) ? null : ProjectsConstants.RecordKinds.Project + ":" + item.ProjectId;
}
