using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Integrations.Rmm.ViewModels;

/// <summary>
/// The editor of an account mapping.
/// </summary>
public class RmmAccountMappingViewModel
{
    public string ConnectionId { get; set; }

    public string ExternalOrganizationId { get; set; }

    public string ExternalOrganizationName { get; set; }

    public string AccountId { get; set; }

    public string DeskId { get; set; }

    [BindNever]
    public string AccountName { get; set; }

    [BindNever]
    public IList<SelectListItem> Connections { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Organizations { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Desks { get; set; } = [];
}
